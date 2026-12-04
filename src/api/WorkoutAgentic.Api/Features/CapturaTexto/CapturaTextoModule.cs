using Microsoft.EntityFrameworkCore;
using WorkoutAgentic.Api.Features.Auth;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Features.CapturaSesion;
using WorkoutAgentic.Api.Features.Nlu;
using WorkoutAgentic.Api.Features.PlanillaApi;
using Microsoft.Extensions.Options;

namespace WorkoutAgentic.Api.Features.CapturaTexto;

// Comando del borde (identificadores en inglés, UI en español).
public sealed record ComandoTextoCaptura(string Texto);

// La captura por texto devuelve el contrato de sesión refrescada y su respuesta.
public sealed record RespuestaCapturaTextoVista(RespuestaSesionActual Respuesta, string MensajeAlumno, bool PreserveDraft = false);

// Slice captura por texto (ADR-0009): el alumno dicta (teclado del celular) o
// escribe; la PWA envía el texto crudo y reutiliza el pipeline NLU → sesión →
// respuesta para mostrar en la SPA.
internal static class CapturaTextoModule
{
    public static IEndpointRouteBuilder MapCapturaTexto(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/capturas").WithTags("Captura")
            .RequireAuthorization().AddEndpointFilter<StudentAccessFilter>();

        group.MapPost("/{alumnoId:int}/texto", Capturar)
            .RequireRateLimiting("capture")
            .WithName("CapturarTexto")
            .WithSummary("Aplica un mensaje dictado/escrito por el alumno y devuelve la sesión refrescada");

        return endpoints;
    }

    private static async Task<IResult> Capturar(
        int alumnoId,
        ComandoTextoCaptura comando,
        CapturasDbContext db,
        IMensajesNlu mensajesNlu,
        ISesionCapturaServicio servicio,
        IPlanillaConsulta consulta,
        CaptureQuota quota,
        CaptureConcurrency concurrency,
        IOptions<CaptureLimitsOptions> limits,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var texto = comando.Texto?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Texto requerido",
                detail: "Escribí o dictá el ejercicio y volvé a enviar.");
        }

        if (texto.Length > limits.Value.MaxTextLength)
            return Results.Problem(statusCode: 400, title: $"El mensaje es demasiado largo. Enviá hasta {limits.Value.MaxTextLength} caracteres por vez.");

        var alumno = await db.Alumnos.AsNoTracking()
            .SingleOrDefaultAsync(a => a.Id == alumnoId, cancellationToken);
        if (alumno is null)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Alumno inexistente");
        }

        using var lease = concurrency.TryAcquire(alumnoId);
        if (lease is null)
        {
            http.Response.Headers.RetryAfter = "5";
            return Results.Problem(statusCode: 429, title: "Hay una captura en curso. Esperá unos segundos y volvé a enviar tu mensaje.",
                extensions: new Dictionary<string, object?> { ["code"] = "capture_busy" });
        }
        // «seguir» es un comando explícito de sesión: no necesita interpretar
        // entidades, esperar al proveedor ni consumir presupuesto de IA.
        var resume = ParseadorAclaraciones.EsSeguir(texto);
        var captures = new List<AnalisisCaptura>();
        var pendingText = texto;
        while (!resume)
        {
            if (!await quota.TryReserveAsync(alumnoId, cancellationToken))
            {
                http.Response.Headers.RetryAfter = Math.Max(1, (int)(DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow).TotalSeconds).ToString();
                return Results.Problem(statusCode: 429, title: "Se alcanzó el límite diario de interpretación. Tu entrenamiento está conservado; podés seguir revisándolo y editarlo manualmente.",
                    extensions: new Dictionary<string, object?> { ["code"] = "capture_quota_exceeded" });
            }
            var result = await mensajesNlu.AnalizarTextoAsync(pendingText, cancellationToken);
            if (result is null || !result.Clasificacion.Exito
                || (result.Clasificacion.Intento is IntentoCaptura.CargaEjercicio or IntentoCaptura.CargaSerie
                    && result.Entidades is null))
            {
                // No aplicar el primer ejercicio si falla la interpretación del siguiente.
                return Results.Problem(statusCode: 503, title: "No pudimos interpretar la captura",
                    detail: "No pudimos interpretar el texto en este momento. Tu dictado sigue en el cuadro; volvé a enviarlo en unos segundos.",
                    extensions: new Dictionary<string, object?> { ["code"] = "capture_analysis_unavailable" });
            }
            var following = result.FollowingExerciseText?.Trim();
            if (string.IsNullOrEmpty(following))
            {
                captures.Add(result with { TextoProcesado = pendingText, FollowingExerciseText = null, FollowingCaptures = null });
                break;
            }
            // La continuación debe ser un sufijo literal más corto: nunca interpretar
            // una frase inventada por el proveedor ni entrar en un ciclo sin progreso.
            var start = pendingText.LastIndexOf(following, StringComparison.OrdinalIgnoreCase);
            if (start <= 0 || start + following.Length != pendingText.Length
                || captures.Count + 1 >= Math.Max(1, limits.Value.MaxExercisesPerMessage))
                return Results.Problem(statusCode: 400, title: "Separá el dictado en mensajes más cortos",
                    detail: "No pude separar con seguridad todos los ejercicios. Tu texto sigue conservado y no cambié las filas.",
                    extensions: new Dictionary<string, object?> { ["code"] = "capture_sequence_ambiguous" });
            captures.Add(result with { TextoProcesado = pendingText[..start].Trim(), FollowingExerciseText = null, FollowingCaptures = null });
            pendingText = following;
        }
        var analisis = resume
            ? new AnalisisCaptura(texto, ClasificacionIntent.Ok(IntentoCaptura.Invalido, null), null, null)
            : captures[0] with { FollowingCaptures = captures.Count > 1 ? captures.Skip(1).ToList() : null };

        var respuesta = await servicio.AplicarTextoAsync(alumnoId, analisis, DateTime.UtcNow, cancellationToken);

        var sesionActual = await consulta.SesionActualAsync(alumnoId, cancellationToken);
        if (sesionActual is null)
        {
            // Paranoya conservadora: el alumno existía al validar el borde.
            throw new InvalidOperationException(
                $"Alumno {alumnoId} desapareció entre aplicar el mensaje y leer la sesión.");
        }

        return Results.Ok(new RespuestaCapturaTextoVista(sesionActual, respuesta.MensajeAlumno, respuesta.PreserveDraft));
    }
}
