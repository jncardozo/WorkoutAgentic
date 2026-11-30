using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.CapturaSesion;

namespace WorkoutAgentic.Api.Features.PlanillaApi;

// Mapeo a las vistas de la SPA (compartido por consulta y mutaciones): las
// entidades del dominio viajan SOLO como proyección DTO acá, nunca crudas.
internal static class VistaPlanilla
{
    public static PlanillaConfirmadaVista MapearPlanillaConfirmada(PlanillaConfirmada planilla) => new(
        planilla.Id,
        planilla.AlumnoId,
        planilla.SesionId,
        // SQLite conserva el valor UTC, pero no DateTime.Kind: enviar Z al navegador.
        DateTime.SpecifyKind(planilla.ConfirmadaUtc, DateTimeKind.Utc),
        [.. planilla.Filas
            .OrderBy(f => f.Orden)
            .Select(f => new FilaConfirmadaVista(
                f.Orden,
                f.EjercicioCanonical,
                f.NroSerie,
                f.Reps,
                f.PesoKg,
                f.Unidad?.ToString(),
                f.TiempoSeg,
                f.Incompleta,
                f.Comments,
                f.Observations,
                f.IsOneRepMax))],
        planilla.Name,
        OneRepMaxProgress.Summarize(planilla));

    public static RespuestaSesionActual Armar(
        int alumnoId,
        string alumnoNombre,
        SesionCaptura? sesion,
        DateTime? now = null) => new(
        new AlumnoVista(alumnoId, alumnoNombre),
        sesion is null ? null : MapearSesion(sesion, now ?? DateTime.UtcNow));

    private static SesionActualVista MapearSesion(SesionCaptura sesion, DateTime now) => new(
        sesion.Id,
        sesion.Estado.ToString(),
        sesion.EjercicioActivoId,
        sesion.Registros.OrderByDescending(r => r.Id)
            .Select(r => r.EjercicioCanonico ?? r.Ejercicio?.NombreCanonico ?? r.EjercicioCrudo)
            .FirstOrDefault(nombre => nombre is not null)
            ?? sesion.EjercicioActivo?.NombreCanonico,
        sesion.OrdenSerieSiguiente,
        sesion.AclaracionPendiente is { } aclaracion
            ? new AclaracionVista(aclaracion.Campo, aclaracion.Reintento)
            : null,
        DateTime.SpecifyKind(sesion.UltimaActividadUtc, DateTimeKind.Utc),
        [.. sesion.Registros
            .OrderBy(r => r.Id)
            .Select(MapearFila)],
        SessionInactivity.RequiresResume(sesion, now),
        SessionInactivity.Deadline(sesion));

    private static FilaParcialVista MapearFila(RegistroParcial fila) => new(
        fila.Id,
        fila.EjercicioId,
        fila.EjercicioCanonico ?? fila.Ejercicio?.NombreCanonico,
        fila.EjercicioCrudo,
        fila.DescripcionPendiente,
        fila.NroSerie,
        fila.Reps,
        fila.PesoKg,
        fila.Unidad?.ToString(),
        fila.TiempoSeg,
        fila.PendienteAclaracion,
        fila.CreadoUtc,
        fila.Comments,
        fila.Observations,
        fila.IsOneRepMax);
}
