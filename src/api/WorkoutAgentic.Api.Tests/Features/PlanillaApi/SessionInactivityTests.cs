using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.PlanillaApi;

public class SessionInactivityTests
{
    [Theory]
    [InlineData(EstadoSesionCaptura.EnCurso, 7199, false)]
    [InlineData(EstadoSesionCaptura.EnCurso, 7200, false)]
    [InlineData(EstadoSesionCaptura.EnCurso, 7201, true)]
    [InlineData(EstadoSesionCaptura.EsperandoAclaracion, 7201, true)]
    [InlineData(EstadoSesionCaptura.Expirada, 0, true)]
    [InlineData(EstadoSesionCaptura.Lista, 100000, false)]
    [InlineData(EstadoSesionCaptura.Confirmada, 100000, false)]
    public void MapSession_WithInactivity_ProjectsReadinessWithoutMutatingState(
        EstadoSesionCaptura state, int idleSeconds, bool requiresResume)
    {
        var now = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
        var lastActivity = DateTime.SpecifyKind(now.AddSeconds(-idleSeconds), DateTimeKind.Unspecified);
        var session = new SesionCaptura { Id = 5, Estado = state, UltimaActividadUtc = lastActivity, RowVersion = 7 };

        var view = VistaPlanilla.Armar(1, "Alumno", session, now).Sesion!;

        Assert.Equal(requiresResume, view.ResumeRequired);
        Assert.Equal(state.ToString(), view.Estado);
        Assert.Equal(state, session.Estado);
        Assert.Equal(lastActivity, session.UltimaActividadUtc);
        Assert.Equal(7, session.RowVersion);
        Assert.Equal(DateTimeKind.Utc, view.UltimaActividadUtc.Kind);
        if (state is EstadoSesionCaptura.EnCurso or EstadoSesionCaptura.EsperandoAclaracion)
        {
            Assert.Equal(DateTime.SpecifyKind(lastActivity.AddHours(2), DateTimeKind.Utc), view.InactivityExpiresUtc);
            Assert.Equal(DateTimeKind.Utc, view.InactivityExpiresUtc!.Value.Kind);
        }
        else Assert.Null(view.InactivityExpiresUtc);
    }
}
