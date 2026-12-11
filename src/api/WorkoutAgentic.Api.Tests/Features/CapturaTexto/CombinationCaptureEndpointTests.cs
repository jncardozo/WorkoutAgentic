using System.Net.Http.Json;
using WorkoutAgentic.Api.Features.Nlu;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.CapturaTexto;

public partial class CapturaTextoEndpointTests
{
    [Fact]
    public async Task Capture_EnumeratedSupersetThenUpdate_KeepsThreeRowsAndConfirmedNotes()
    {
        const string source = "Press de banca súper serie con flexiones de brazos primera serie 12 repeticiones con 20 kg y 20 flexiones segunda serie 8 con 60 kg y 10 flexiones tercera serie 8 con 80 kg y 10 flexiones";
        var entities = new EntidadesNlu("Press de banca", null, null, null, null, null, null, null, null, null, "Press de banca",
            Series: [new(1, 12, 20, Observations: "Superserie con 20 flexiones de brazos"),
                new(2, 8, 60, Observations: "Superserie con 10 flexiones de brazos"),
                new(3, 8, 80, Observations: "Superserie con 10 flexiones de brazos")],
            CombinedExercises: [new("Press de banca", true), new("flexiones de brazos", false)], SeriesFromOrdinals: true);
        _nlu.Guion(source, new(source, Clasif(IntentoCaptura.CargaEjercicio), entities, null));
        using var client = await Client();
        var first = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = source });
        first.EnsureSuccessStatusCode();
        var initialRows = Deserialize(await first.Content.ReadAsStringAsync()).Respuesta.Sesion!.Filas;
        Assert.Equal(3, initialRows.Count);
        const string update = "Press de banca superserie con flexiones de brazos primera serie 12 con 25 kg y 20 flexiones segunda serie 8 con 65 kg y 10 flexiones tercera serie 8 con 85 kg y 10 flexiones";
        _nlu.Guion(update, new(update, Clasif(IntentoCaptura.CargaSerie), entities with
        {
            Series = [new(1, 12, 25, Observations: "Superserie con 20 flexiones de brazos"),
                new(2, 8, 65, Observations: "Superserie con 10 flexiones de brazos"),
                new(3, 8, 85, Observations: "Superserie con 10 flexiones de brazos")],
        }, null));

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = update });

        response.EnsureSuccessStatusCode();
        var rows = Deserialize(await response.Content.ReadAsStringAsync()).Respuesta.Sesion!.Filas;
        Assert.Equal(initialRows.Select(row => row.Id), rows.Select(row => row.Id));
        Assert.Equal(new decimal?[] { 25, 65, 85 }, rows.Select(row => row.PesoKg));
        Assert.Equal(initialRows.Select(row => row.Observations), rows.Select(row => row.Observations));
        var confirmed = await client.PostAsJsonAsync("/api/planillas/confirmar", new { alumnoId = 1 });
        confirmed.EnsureSuccessStatusCode();
        var snapshot = await confirmed.Content.ReadFromJsonAsync<PlanillaConfirmadaVista>(JsonOptions);
        Assert.Equal(rows.Select(row => row.Observations), snapshot!.Filas.Select(row => row.Observations));
    }

    [Fact]
    public async Task Capture_TrisetWithTwoMembers_ReturnsNoticeWithoutAThirdExercise()
    {
        const string source = "Press inclinado triserie con flexiones una serie 12 con 20 kg y 10 flexiones";
        var entities = new EntidadesNlu("Press inclinado", null, 1, 12, 20, null, null, null, null, null, "Press inclinado",
            Observations: "Triserie con 10 flexiones", CombinedExercises: [new("Press inclinado", true), new("flexiones", false)]);
        _nlu.Guion(source, new(source, Clasif(IntentoCaptura.CargaEjercicio), entities, null));

        var response = await (await Client()).PostAsJsonAsync("/api/capturas/1/texto", new { texto = source });

        response.EnsureSuccessStatusCode();
        var body = Deserialize(await response.Content.ReadAsStringAsync());
        Assert.Contains("Dictaste triserie pero mencionaste dos ejercicios", body.MensajeAlumno);
        Assert.False(body.PreserveDraft);
        Assert.Equal("Press inclinado", Assert.Single(body.Respuesta.Sesion!.Filas).EjercicioCanonico);
    }
}
