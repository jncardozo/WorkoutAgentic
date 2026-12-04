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
        if (!resume && !await quota.TryReserveAsync(alumnoId, cancellationToken))
        {
            http.Response.Headers.RetryAfter = Math.Max(1, (int)(DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow).TotalSeconds).ToString();
            return Results.Problem(statusCode: 429, title: "Se alcanzó el límite diario de interpretación. Tu entrenamiento está conservado; podés seguir revisándolo y editarlo manualmente.",
                extensions: new Dictionary<string, object?> { ["code"] = "capture_quota_exceeded" });
        }
        var analisis = resume
            ? new AnalisisCaptura(texto, ClasificacionIntent.Ok(IntentoCaptura.Invalido, null), null, null)
            : await mensajesNlu.AnalizarTextoAsync(texto, cancellationToken);
        if (analisis is null || !analisis.Clasificacion.Exito
            || (analisis.Clasificacion.Intento is IntentoCaptura.CargaEjercicio or IntentoCaptura.CargaSerie
                && analisis.Entidades is null))
        {
            // Una etapa del análisis falló (sin dato inventado): estado 503,
            // reintentable — nada se aplicó a la sesión.
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "No pudimos interpretar la captura",
                detail: "No pudimos interpretar el texto en este momento. Tu dictado sigue en el cuadro; volvé a enviarlo en unos segundos.",
                extensions: new Dictionary<string, object?> { ["code"] = "capture_analysis_unavailable" });
        }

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
