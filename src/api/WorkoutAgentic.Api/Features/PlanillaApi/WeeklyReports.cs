using System.Globalization;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;

namespace WorkoutAgentic.Api.Features.PlanillaApi;

public sealed record WeeklyExerciseView(string Name, string? MuscleGroup, List<FilaConfirmadaVista> Rows);
public sealed record WeeklyTrainingView(int Id, string Name, DateTime ConfirmedUtc, List<WeeklyExerciseView> Exercises);
public sealed record WeeklyReportView(string WeekStart, string WeekEnd, List<WeeklyTrainingView> Trainings);
public sealed record ExerciseGroupRequest(string? Exercise, string? MuscleGroup);
public sealed record WeeklyEmailRequest(string? Correo);

internal sealed class WeeklyReports(CapturasDbContext db)
{
    internal static readonly TimeZoneInfo TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
    internal static string ExerciseKey(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    internal static bool TryWeek(string value, out DateOnly monday) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out monday)
        && monday.DayOfWeek == DayOfWeek.Monday && monday.Year is >= 2000 and < 9999;

    internal async Task<WeeklyReportView> ReadAsync(int studentId, DateOnly monday, CancellationToken cancellationToken)
    {
        var start = TimeZoneInfo.ConvertTimeToUtc(monday.ToDateTime(TimeOnly.MinValue), TimeZone);
        var end = TimeZoneInfo.ConvertTimeToUtc(monday.AddDays(7).ToDateTime(TimeOnly.MinValue), TimeZone);
        var plans = await db.PlanillasConfirmadas.AsNoTracking().Include(plan => plan.Filas)
            .Where(plan => plan.AlumnoId == studentId && plan.ConfirmadaUtc >= start && plan.ConfirmadaUtc < end)
            .OrderBy(plan => plan.ConfirmadaUtc).ThenBy(plan => plan.Id).ToListAsync(cancellationToken);
        var groups = await db.StudentExerciseGroups.AsNoTracking().Where(item => item.StudentId == studentId)
            .ToDictionaryAsync(item => item.ExerciseKey, item => item.MuscleGroup, cancellationToken);
        return new(monday.ToString("yyyy-MM-dd"), monday.AddDays(6).ToString("yyyy-MM-dd"),
            plans.Select(plan => new WeeklyTrainingView(plan.Id, plan.Name ?? $"Entrenamiento #{plan.Id}",
                DateTime.SpecifyKind(plan.ConfirmadaUtc, DateTimeKind.Utc),
                VistaPlanilla.MapearPlanillaConfirmada(plan).Filas.GroupBy(row => ExerciseKey(row.EjercicioCanonical))
                    .Select(exercise => new WeeklyExerciseView(exercise.First().EjercicioCanonical,
                        groups.GetValueOrDefault(exercise.Key), exercise.ToList())).ToList())).ToList());
    }

    internal async Task<IResult> SetGroupAsync(int studentId, ExerciseGroupRequest request, CancellationToken cancellationToken)
    {
        var name = request.Exercise?.Trim();
        var muscleGroup = string.IsNullOrWhiteSpace(request.MuscleGroup) ? null : request.MuscleGroup.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 500 || muscleGroup?.Length > 120
            || name.Any(InvalidCharacter) || muscleGroup?.Any(InvalidCharacter) == true)
            return Results.Problem(statusCode: 400, title: "Usá un ejercicio válido y un grupo muscular de hasta 120 caracteres, en una sola línea.");
        var key = ExerciseKey(name);
        var ownExercises = await db.PlanillasFilas.AsNoTracking()
            .Where(row => row.Planilla != null && row.Planilla.AlumnoId == studentId && row.Planilla.DeletedUtc == null)
            .Select(row => row.EjercicioCanonical).Distinct().ToListAsync(cancellationToken);
        if (!ownExercises.Any(exercise => ExerciseKey(exercise) == key)) return Results.NotFound();
        var saved = await db.StudentExerciseGroups.FindAsync([studentId, key], cancellationToken);
        if (saved is null) db.StudentExerciseGroups.Add(new() { StudentId = studentId, ExerciseKey = key, MuscleGroup = muscleGroup });
        else saved.MuscleGroup = muscleGroup;
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException) { return Results.Problem(statusCode: 409, title: "El grupo cambió en otra ventana. Volvé a intentar."); }
        return Results.Ok(new { exercise = name, muscleGroup });
    }

    private static bool InvalidCharacter(char character) => char.IsControl(character) || character is '\u2028' or '\u2029';

    internal static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/semanal/{alumnoId:int}/{weekStart}", async (int alumnoId, string weekStart, WeeklyReports reports, CancellationToken ct) =>
            !TryWeek(weekStart, out var monday) ? InvalidWeek() : Results.Ok(await reports.ReadAsync(alumnoId, monday, ct)));
        group.MapGet("/semanal/{alumnoId:int}/{weekStart}/pdf", async (int alumnoId, string weekStart, WeeklyReports reports, CancellationToken ct) =>
        {
            if (!TryWeek(weekStart, out var monday)) return InvalidWeek();
            var report = await reports.ReadAsync(alumnoId, monday, ct);
            if (report.Trainings.Count == 0) return EmptyWeek();
            var file = PlanillaArchivoFactory.WeeklyPdf(report);
            return Results.File(file.Contenido, file.TipoContenido, file.Nombre);
        });
        group.MapPut("/grupos-musculares/{alumnoId:int}", async (int alumnoId, ExerciseGroupRequest request, WeeklyReports reports, CancellationToken ct) =>
            await reports.SetGroupAsync(alumnoId, request, ct));
        group.MapPost("/semanal/{alumnoId:int}/{weekStart}/correo", async (int alumnoId, string weekStart, WeeklyEmailRequest request,
            WeeklyReports reports, EmailDeliverySender sender, CancellationToken ct) =>
        {
            if (!TryWeek(weekStart, out var monday)) return InvalidWeek();
            if (string.IsNullOrWhiteSpace(request.Correo) || request.Correo != request.Correo.Trim()
                || request.Correo.Contains('\r') || request.Correo.Contains('\n') || !MailAddress.TryCreate(request.Correo, out _))
                return Results.Problem(statusCode: 400, title: "Escribí una dirección de correo válida.");
            var report = await reports.ReadAsync(alumnoId, monday, ct);
            if (report.Trainings.Count == 0) return EmptyWeek();
            var result = await sender.SendAsync(request.Correo, $"Tu reporte semanal del {monday:dd/MM/yyyy}",
                $"Adjuntamos el reporte de la semana del {monday:dd/MM/yyyy} al {monday.AddDays(6):dd/MM/yyyy} desde WorkoutAgentic.",
                PlanillaArchivoFactory.WeeklyPdf(report), ct);
            return result switch
            {
                EstadoEnvioCorreo.Enviado => Results.Ok(new RespuestaEnviarPlanillaCorreo($"El reporte semanal se envió a {request.Correo}.")),
                EstadoEnvioCorreo.ConfiguracionIncompleta => Results.Problem(statusCode: 503, title: "El envío por email no está disponible. Podés descargar el PDF."),
                _ => Results.Problem(statusCode: 502, title: "No pudimos enviar el email. Intentá nuevamente más tarde."),
            };
        });
    }

    private static IResult InvalidWeek() => Results.Problem(statusCode: 400, title: "Elegí una semana válida, de lunes a domingo.");
    private static IResult EmptyWeek() => Results.Problem(statusCode: 404, title: "No hay entrenamientos confirmados en esa semana.");
}
