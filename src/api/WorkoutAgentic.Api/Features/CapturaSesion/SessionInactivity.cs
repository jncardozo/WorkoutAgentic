using WorkoutAgentic.Api.Data.Entities;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal static class SessionInactivity
{
    internal static readonly TimeSpan MaximumIdleTime = TimeSpan.FromHours(2);

    internal static DateTime? Deadline(SesionCaptura session) =>
        session.Estado is EstadoSesionCaptura.EnCurso or EstadoSesionCaptura.EsperandoAclaracion
            ? DateTime.SpecifyKind(session.UltimaActividadUtc, DateTimeKind.Utc) + MaximumIdleTime
            : null;

    internal static bool RequiresResume(SesionCaptura session, DateTime now) =>
        session.Estado == EstadoSesionCaptura.Expirada || (Deadline(session) is { } deadline && now > deadline);
}
