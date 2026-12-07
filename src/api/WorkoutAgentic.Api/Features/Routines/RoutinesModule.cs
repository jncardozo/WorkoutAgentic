using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Xml;
using Microsoft.EntityFrameworkCore;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Features.Auth;
using WorkoutAgentic.Api.Features.CapturaTexto;

namespace WorkoutAgentic.Api.Features.Routines;

internal static class RoutinesModule
{
    public static IServiceCollection AddRoutines(this IServiceCollection services)
    {
        services.AddOptions<RoutineImportOptions>().BindConfiguration(RoutineImportOptions.SectionName);
        services.AddScoped<IRoutinePdfReader, PdfRoutineReader>();
        services.AddScoped<DriveRoutineSource>();
        services.AddHttpClient("routine-drive", client => client.Timeout = TimeSpan.FromSeconds(40))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        return services;
    }

    public static IEndpointRouteBuilder MapRoutines(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/rutinas/{alumnoId:int}").WithTags("Rutinas")
            .RequireAuthorization().AddEndpointFilter<StudentAccessFilter>();
        group.MapGet("", async (int alumnoId, CapturasDbContext db, CancellationToken ct) =>
        {
            var rows = await db.ImportedRoutines.AsNoTracking().Where(r => r.StudentId == alumnoId && r.Confirmed)
                .OrderByDescending(r => r.CreatedUtc).Select(r => new { r.Id, r.Name, r.FileName, r.CreatedUtc, r.ExerciseIdsJson }).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new RoutineSummary(r.Id, r.Name, r.FileName, r.CreatedUtc,
                JsonSerializer.Deserialize<List<string>>(r.ExerciseIdsJson, RoutineFormat.Json)!.Count)));
        });
        group.MapPost("/archivo", Upload).RequireRateLimiting("capture");
        group.MapPost("/drive", ImportDrive).RequireRateLimiting("capture");
        group.MapGet("/{routineId:int}", async (int alumnoId, int routineId, CapturasDbContext db, CancellationToken ct) =>
        {
            var routine = await Find(db, alumnoId, routineId, ct);
            return routine is null ? Missing() : Results.Ok(RoutineFormat.View(routine));
        });
        group.MapGet("/{routineId:int}/original", async (int alumnoId, int routineId, CapturasDbContext db, CancellationToken ct) =>
        {
            var original = await db.ImportedRoutines.AsNoTracking().Where(r => r.Id == routineId && r.StudentId == alumnoId)
                .Select(r => new { r.Original, r.ContentType, r.FileName }).SingleOrDefaultAsync(ct);
            return original is null ? Missing() : Results.File(original.Original, original.ContentType, original.FileName);
        });
        group.MapDelete("/{routineId:int}/borrador", async (int alumnoId, int routineId, CapturasDbContext db, CancellationToken ct) =>
        {
            await db.ImportedRoutines.Where(r => r.StudentId == alumnoId && r.Id == routineId && !r.Confirmed).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
        group.MapPost("/{routineId:int}/confirmar", Confirm);
        group.MapPut("/{routineId:int}/ejercicios", EnableExercises);
        group.MapGet("/{routineId:int}/semanas", async (int alumnoId, int routineId, CapturasDbContext db, CancellationToken ct) =>
        {
            if (!await db.ImportedRoutines.AnyAsync(r => r.Id == routineId && r.StudentId == alumnoId && r.Confirmed, ct)) return Missing();
            return Results.Ok(await db.RoutineNotes.AsNoTracking().Where(n => n.RoutineId == routineId)
                .Select(n => n.WeekStart).Distinct().OrderDescending().ToListAsync(ct));
        });
        group.MapGet("/{routineId:int}/semanas/{week}", Notes);
        group.MapPut("/{routineId:int}/semanas/{week}/{exerciseId}", SaveNote).RequireRateLimiting("capture");
        return endpoints;
    }

    private static Task<ImportedRoutine?> Find(CapturasDbContext db, int studentId, int routineId, CancellationToken ct) =>
        db.ImportedRoutines.AsNoTracking().Where(r => r.Id == routineId && r.StudentId == studentId)
            .Select(r => new ImportedRoutine { Id = r.Id, StudentId = r.StudentId, Name = r.Name, FileName = r.FileName,
                ContentType = r.ContentType, LayoutJson = r.LayoutJson, ExerciseIdsJson = r.ExerciseIdsJson,
                Confirmed = r.Confirmed, CreatedUtc = r.CreatedUtc }).SingleOrDefaultAsync(ct);

    private static async Task<IResult> Upload(int alumnoId, HttpRequest request, CapturasDbContext db,
        IRoutinePdfReader pdf, CaptureQuota quota, CaptureConcurrency concurrency, CancellationToken ct)
    {
        try
        {
            if (!request.HasFormContentType) return Problem("Elegí un archivo PDF, Excel .xlsx o Word .docx.", 400);
            if (request.ContentLength > RoutineFormat.MaxBytes + 65536) return Problem("El archivo supera el límite de 10 MB.", 413);
            var form = await request.ReadFormAsync(ct);
            if (form.Files.Count != 1 || form.Files[0].Length == 0) return Problem("Elegí un único archivo con contenido.", 400);
            var file = form.Files[0];
            await using var stream = file.OpenReadStream();
            var bytes = await DriveRoutineSource.ReadLimitedAsync(stream, ct);
            return await Import(alumnoId, bytes, file.FileName, db, pdf, quota, concurrency, ct);
        }
        catch (Exception ex) when (ImportFailure(ex)) { return ImportProblem(ex); }
    }

    private static async Task<IResult> ImportDrive(int alumnoId, DriveImportRequest request, DriveRoutineSource source,
        CapturasDbContext db, IRoutinePdfReader pdf, CaptureQuota quota, CaptureConcurrency concurrency, CancellationToken ct)
    {
        try
        {
            var (bytes, name) = await source.ReadAsync(request.Url, ct);
            return await Import(alumnoId, bytes, name, db, pdf, quota, concurrency, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return Problem("La descarga tardó demasiado. Intentá nuevamente.", 503); }
        catch (Exception ex) when (ImportFailure(ex)) { return ImportProblem(ex); }
    }

    private static async Task<IResult> Import(int studentId, byte[] bytes, string name, CapturasDbContext db,
        IRoutinePdfReader pdf, CaptureQuota quota, CaptureConcurrency concurrency, CancellationToken ct)
    {
        using var lease = concurrency.TryAcquire(studentId);
        if (lease is null) return Problem("Hay una importación o captura en curso. Esperá unos segundos.", 429);
        await db.ImportedRoutines.Where(r => r.StudentId == studentId && !r.Confirmed && r.CreatedUtc < DateTime.UtcNow.AddDays(-1)).ExecuteDeleteAsync(ct);
        if (await db.ImportedRoutines.CountAsync(r => r.StudentId == studentId, ct) >= 50)
            return Problem("Alcanzaste el límite de 50 rutinas. Contactá al administrador para ampliar el espacio.", 409);
        var extension = Detect(bytes);
        RoutineLayout layout;
        if (extension == ".pdf")
        {
            if (!await quota.TryReserveAsync(studentId, ct)) return Problem("Se alcanzó el límite diario de lectura con IA. Podés seguir registrando comentarios o importar Excel y Word.", 429);
            layout = await pdf.ReadAsync(bytes, ct);
        }
        else layout = OfficeRoutineReader.Read(bytes, extension);
        RoutineFormat.Validate(layout);
        name = Path.GetFileName(name.Replace('\\', '/'));
        if (name.Length > 180) name = name[..180];
        if (name.Any(char.IsControl) || name.Length == 0) name = "Rutina";
        if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) name += extension;
        var title = Path.GetFileNameWithoutExtension(name);
        var routine = new ImportedRoutine
        {
            StudentId = studentId, Name = title[..Math.Min(title.Length, 120)], FileName = name, Original = bytes,
            ContentType = extension switch { ".pdf" => "application/pdf", ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", _ => "application/vnd.openxmlformats-officedocument.wordprocessingml.document" },
            LayoutJson = JsonSerializer.Serialize(layout, RoutineFormat.Json),
        };
        db.ImportedRoutines.Add(routine);
        await db.SaveChangesAsync(ct);
        return Results.Ok(RoutineFormat.View(routine));
    }

    internal static string Detect(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith("%PDF-"u8)) return ".pdf";
        if (bytes.AsSpan().StartsWith("PK\x03\x04"u8))
        {
            using var stream = new MemoryStream(bytes);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            if (zip.GetEntry("xl/workbook.xml") is not null) return ".xlsx";
            if (zip.GetEntry("word/document.xml") is not null) return ".docx";
        }
        throw new RoutineImportException("Formato no compatible. Usá PDF, Excel .xlsx o Word .docx. Convertí los archivos .xls o .doc antes de cargarlos.", 415);
    }

    private static async Task<IResult> Confirm(int alumnoId, int routineId, ConfirmRoutineRequest request, CapturasDbContext db, CancellationToken ct)
    {
        var routine = await Find(db, alumnoId, routineId, ct);
        if (routine is null) return Missing();
        if (routine.Confirmed) return Problem("La rutina ya fue importada.", 409);
        var name = request.Name?.Trim();
        if (name is not { Length: > 0 and <= 120 } || name.Any(char.IsControl)) return Problem("Escribí un nombre de hasta 120 caracteres.", 400);
        var ids = request.ExerciseIds;
        var cells = RoutineFormat.Read(routine).Sheets.SelectMany(s => s.Cells).ToDictionary(c => c.Id);
        if (ids is not { Count: > 0 and <= 1000 } || ids.Distinct().Count() != ids.Count
            || ids.Any(id => string.IsNullOrWhiteSpace(id) || !cells.TryGetValue(id, out var cell) || string.IsNullOrWhiteSpace(cell.Text)))
            return Problem("Revisá la columna de ejercicios para preparar las celdas de registro.", 400);
        var json = JsonSerializer.Serialize(ids, RoutineFormat.Json);
        var changed = await db.ImportedRoutines.Where(r => r.Id == routineId && r.StudentId == alumnoId && !r.Confirmed)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Name, name).SetProperty(r => r.ExerciseIdsJson, json).SetProperty(r => r.Confirmed, true), ct);
        if (changed == 0) return Problem("La rutina ya fue importada o cambió. Actualizá la vista.", 409);
        routine.Name = name; routine.ExerciseIdsJson = json; routine.Confirmed = true;
        return Results.Ok(RoutineFormat.View(routine));
    }

    private static bool ValidWeek(string week) => DateOnly.TryParseExact(week, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
        && date.DayOfWeek == DayOfWeek.Monday;

    private static async Task<IResult> EnableExercises(int alumnoId, int routineId, EnableRoutineExercisesRequest request,
        CapturasDbContext db, CancellationToken ct)
    {
        var routine = await Find(db, alumnoId, routineId, ct);
        if (routine is null || !routine.Confirmed) return Missing();
        var cells = RoutineFormat.Read(routine).Sheets.SelectMany(s => s.Cells).ToDictionary(c => c.Id);
        if (request.ExerciseIds is not { Count: > 0 and <= 1000 } || request.ExerciseIds.Any(id =>
            string.IsNullOrWhiteSpace(id) || !cells.TryGetValue(id, out var cell) || string.IsNullOrWhiteSpace(cell.Text)))
            return Problem("No pudimos identificar las filas de ejercicio. Revisá la columna de ejercicios.", 400);
        var ids = RoutineFormat.Exercises(routine).Concat(request.ExerciseIds).Distinct().ToList();
        if (ids.Count > 1000) return Problem("La rutina supera el límite de 1000 ejercicios.", 400);
        var previous = routine.ExerciseIdsJson;
        var updated = JsonSerializer.Serialize(ids, RoutineFormat.Json);
        if (updated != previous)
        {
            var changed = await db.ImportedRoutines.Where(r => r.Id == routineId && r.StudentId == alumnoId && r.ExerciseIdsJson == previous)
                .ExecuteUpdateAsync(set => set.SetProperty(r => r.ExerciseIdsJson, updated), ct);
            if (changed == 0) return Problem("La rutina cambió en otra pestaña. Actualizá para habilitar los registros.", 409);
            routine.ExerciseIdsJson = updated;
        }
        return Results.Ok(RoutineFormat.View(routine));
    }

    private static async Task<IResult> Notes(int alumnoId, int routineId, string week, CapturasDbContext db, CancellationToken ct)
    {
        if (!ValidWeek(week)) return Problem("Elegí la fecha de inicio de semana (lunes).", 400);
        if (!await db.ImportedRoutines.AnyAsync(r => r.Id == routineId && r.StudentId == alumnoId && r.Confirmed, ct)) return Missing();
        var notes = await db.RoutineNotes.AsNoTracking().Where(n => n.RoutineId == routineId && n.WeekStart == week).ToListAsync(ct);
        return Results.Ok(notes.Select(RoutineFormat.View));
    }

    private static async Task<IResult> SaveNote(int alumnoId, int routineId, string week, string exerciseId,
        SaveRoutineNoteRequest request, CapturasDbContext db, CancellationToken ct)
    {
        if (!ValidWeek(week) || request.Text is null || request.Text.Length > 12000)
            return Problem("Revisá la semana y usá un registro de hasta 12000 caracteres.", 400);
        var routine = await Find(db, alumnoId, routineId, ct);
        if (routine is null || !routine.Confirmed || !RoutineFormat.Exercises(routine).Contains(exerciseId)) return Missing();
        var note = await db.RoutineNotes.SingleOrDefaultAsync(n => n.RoutineId == routineId && n.ExerciseId == exerciseId && n.WeekStart == week, ct);
        if (note is null)
        {
            if (request.Revision is not null) return Conflict();
            note = new RoutineNote { RoutineId = routineId, ExerciseId = exerciseId, WeekStart = week };
            db.RoutineNotes.Add(note);
        }
        else if (note.Revision != request.Revision) return Conflict();
        note.Text = request.Text;
        note.Revision = Guid.NewGuid().ToString("N");
        note.UpdatedUtc = DateTime.UtcNow;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 }) { return Conflict(); }
        return Results.Ok(RoutineFormat.View(note));
    }

    private static bool ImportFailure(Exception ex) => ex is RoutineImportException or InvalidDataException or XmlException or HttpRequestException or JsonException or OverflowException or ArgumentException;
    private static IResult ImportProblem(Exception ex) => ex is RoutineImportException failure ? Problem(failure.Message, failure.Status)
        : Problem("No pudimos leer el archivo completo. Verificá que sea válido y probá cargar una copia desde tu dispositivo.");
    private static IResult Missing() => Problem("Rutina o ejercicio inexistente.", 404);
    private static IResult Conflict() => Problem("Este registro cambió en otra pestaña o dispositivo. Tu borrador se conserva; consultá la versión guardada antes de volver a guardar.", 409);
    private static IResult Problem(string title, int status = 422) => Results.Problem(statusCode: status, title: title);
}
