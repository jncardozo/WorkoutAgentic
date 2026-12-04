using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.CapturaSesion;

public sealed partial class SeriesCaptureTests
{
    [Fact]
    public async Task Capture_RecordedProviderDischarge_KeepsMainValuesAndSeparateCommentsPerSeries()
    {
        // Respuesta real de Gemini del 04/12/2026 para un ejemplo ficticio.
        // Se reproduce localmente: esta regresión nunca consulta al proveedor.
        const string providerOutput = """
            {
              "intent": "CARGA_EJERCICIO", "confianza": 0.98,
              "ejercicio": "Prensa", "ejercicio_normalizado": "Prensa",
              "serie": null, "cantidad_series": 2,
              "repeticiones": 12, "peso": 60.0, "unidad": "kg",
              "tiempo_segundos": null, "descanso_segundos": null,
              "comentarios": null, "observaciones": null, "ultima_serie": null,
              "siguiente_ejercicio_texto": null, "es_rm": null,
              "series": [
                { "serie": 1, "repeticiones": 12, "peso": 60.0, "unidad": "kg",
                  "comentarios": "aproximación", "observaciones": null, "es_rm": null },
                { "serie": 2, "repeticiones": 12, "peso": 60.0, "unidad": "kg",
                  "comentarios": "efectiva",
                  "observaciones": "descarga de ocho repeticiones y veinte kilos", "es_rm": null }
              ],
              "aclarar": null
            }
            """;
        using var http = new HttpClient(new NluResponseHandler(providerOutput));
        var nlu = new GeminiNlu(http, Options.Create(new GeminiOptions { ApiKey = "test" }), NullLogger<GeminiNlu>.Instance);
        var pipeline = new CapturaTextoNlu(nlu, nlu, NullLogger<CapturaTextoNlu>.Instance);
        var analysis = await pipeline.AnalizarTextoAsync(
            "Prensa dos series de doce con sesenta kilos, primera serie de aproximación, segunda serie efectiva con descarga de ocho repeticiones y veinte kilos", default);

        var result = await service.AplicarTextoAsync(studentId, analysis!, now, default);

        Assert.True(result.Accepted);
        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => { Assert.Equal(12, row.Reps); Assert.Equal(60, row.PesoKg); });
        Assert.Equal(new[] { "aproximación", "efectiva" }, rows.Select(row => row.Comments));
        Assert.Equal(new[] { null, "descarga de ocho repeticiones y veinte kilos" }, rows.Select(row => row.Observations));
    }

    [Theory]
    [InlineData("super serie con 20 flexiones de brazo")]
    [InlineData("superserie con 20 flexiones de brazo")]
    [InlineData("drop set 8 repeticiones con 10 kg")]
    [InlineData("dropset 8 repeticiones con 10 kg")]
    [InlineData("descarga con 10 kg")]
    [InlineData("serie descendente 8 con 10")]
    [InlineData("rest pause de 15 segundos y 3 repeticiones")]
    [InlineData("rest-pause de 15 segundos")]
    [InlineData("biserie con flexiones")]
    [InlineData("triserie con flexiones y fondos")]
    [InlineData("serie gigante con flexiones y fondos")]
    public async Task Capture_ImplicitTechnique_GoesToNotesAndPreservesMainData(string note)
    {
        var result = await ApplyNamed(Entities(count: 2, reps: 12, weight: 40) with
        {
            Comments = "efectiva", Observations = note,
        }, $"Press de banca 2 series efectivas 12 repeticiones con 40 kg, {note}");

        Assert.True(result.Accepted);
        Assert.All(await Rows(), row =>
        {
            Assert.Equal("Press de banca", row.EjercicioCanonico);
            Assert.Equal(12, row.Reps);
            Assert.Equal(40, row.PesoKg);
            Assert.Equal("efectiva", row.Comments);
            Assert.Equal(note, row.Observations);
        });
    }

    [Fact]
    public async Task Capture_SupersetWithMainDataAfterMarker_DoesNotCreateComplementRows()
    {
        const string note = "Super serie con 20 flexiones de brazo";
        await ApplyNamed(Entities("Press de banca inclinado", count: 1, reps: 12, weight: 20)
            with { Observations = note }, "Press de banca inclinado una serie, super serie con flexiones de brazo, 20 kilogramos de press de banca, 12 repeticiones con 20 flexiones de brazo");

        var row = Assert.Single(await Rows());
        Assert.Equal("Press de banca inclinado", row.EjercicioCanonico);
        Assert.Equal(12, row.Reps);
        Assert.Equal(20, row.PesoKg);
        Assert.Equal(note, row.Observations);
    }

    [Fact]
    public async Task Capture_NextSeriesEndsTechnique_UpdatesFourthNormally()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 30));
        await ApplyNamed(Entities(null) with
        {
            Series = [new(3, 12, 40, Observations: "Drop set 8 con 10"), new(4, 10, 50)],
        }, "Tercera serie 12 con 40 drop set 8 con 10, cuarta serie 10 con 50");

        var rows = await Rows();
        Assert.Equal(new int?[] { 10, 10, 12, 10 }, rows.Select(row => row.Reps));
        Assert.Equal(new decimal?[] { 30, 30, 40, 50 }, rows.Select(row => row.PesoKg));
        Assert.Equal(new[] { null, null, "Drop set 8 con 10", null }, rows.Select(row => row.Observations));
    }

    [Theory]
    [InlineData("drop set 8 repeticiones con 10 kg")]
    [InlineData("serie descendente 8 repeticiones con 10 kg")]
    [InlineData("rest pause de 15 segundos y 3 repeticiones")]
    public async Task Capture_StandaloneTechnique_FillsOnlyEmptyNotesOfLastExercise(string note)
    {
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 60));
        await Apply(Entities(count: 3, reps: 12, weight: 40) with { Series = [new(1, Observations: "Nota anterior")] });
        await ApplyNamed(Entities(null) with { Observations = note }, note);

        var rows = await Rows();
        Assert.All(rows.Take(2), row => Assert.Null(row.Observations));
        Assert.Equal(new[] { "Nota anterior", note, note }, rows.Skip(2).Select(row => row.Observations));
        Assert.All(rows.Skip(2), row => { Assert.Equal(12, row.Reps); Assert.Equal(40, row.PesoKg); });
    }

    [Fact]
    public async Task Capture_NamedEarlierExerciseTechnique_ResolvesLastRealSeries()
    {
        await Apply(Entities("Press inclinado", count: 4, reps: 12, weight: 40));
        await Apply(Entities("Press inclinado", count: 2, reps: 10, weight: 50));
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 60));
        await ApplyNamed(Entities("Press inclinado") with
        {
            TargetsLastSeries = true, Observations = "Drop set 8 repeticiones con 10 kg",
        }, "Press inclinado, última serie, drop set 8 repeticiones con 10 kg");

        var row = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal("Press inclinado", row.EjercicioCanonico);
        Assert.Equal(6, row.NroSerie);
        Assert.Equal(10, row.Reps);
        Assert.Equal(50, row.PesoKg);
    }

    [Theory]
    [InlineData("lost_note")]
    [InlineData("complement_name")]
    [InlineData("complement_normalized_only")]
    [InlineData("drop_values")]
    [InlineData("standalone_values")]
    [InlineData("swallowed_next_series")]
    public async Task Capture_BrokenTechniqueExtraction_RejectsWithoutWriting(string defect)
    {
        await Apply(Entities(count: 2, reps: 12, weight: 40));
        var before = JsonSerializer.Serialize(await Rows());
        var entities = Entities(count: 1, reps: 12, weight: 40) with { Observations = "Drop set 8 repeticiones con 10 kg" };
        var source = "Press de banca una serie 12 repeticiones con 40 kg, drop set 8 repeticiones con 10 kg";
        if (defect == "lost_note") entities = entities with { Observations = null };
        if (defect == "complement_name") entities = entities with { EjercicioTexto = "Flexiones", EjercicioNormalizado = "Flexiones" };
        if (defect == "complement_normalized_only") entities = entities with { EjercicioTexto = null, EjercicioNormalizado = "Flexiones" };
        if (defect == "drop_values") entities = entities with { Reps = 8, PesoKg = 10 };
        if (defect == "standalone_values") source = "Drop set 8 repeticiones con 10 kg";
        if (defect == "swallowed_next_series")
        {
            source += ", segunda serie 10 con 50";
            entities = entities with { Observations = "Drop set 8 repeticiones con 10 kg, segunda serie 10 con 50" };
        }

        var result = await ApplyNamed(entities, source);

        Assert.True(result.PreserveDraft);
        Assert.False(result.Accepted);
        Assert.Equal(before, JsonSerializer.Serialize(await Rows()));
    }

    [Fact]
    public async Task Capture_IndependentExerciseSequence_IsAtomicAndLeavesLastBatchActive()
    {
        var next = new AnalisisCaptura("Remo 2 series 10 con 60", ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1),
            Entities("Remo", count: 2, reps: 10, weight: 60), null);
        var first = new AnalisisCaptura("Press de banca una serie 12 con 40 drop set 8 con 10",
            ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1),
            Entities(count: 1, reps: 12, weight: 40) with { Observations = "Drop set 8 con 10" }, null,
            FollowingCaptures: [next]);

        Assert.True((await service.AplicarTextoAsync(studentId, first, now, default)).Accepted);
        await Apply(Entities(null) with { Series = [new(1, Weight: 65)] });

        var rows = await Rows();
        Assert.Equal(new[] { "Press de banca", "Remo", "Remo" }, rows.Select(row => row.EjercicioCanonico));
        Assert.Equal(new decimal?[] { 40, 65, 60 }, rows.Select(row => row.PesoKg));
        Assert.Equal(new[] { "Drop set 8 con 10", null, null }, rows.Select(row => row.Observations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_SequenceWithInvalidLaterExercise_RollsBackEverything(bool existingSession)
    {
        if (existingSession) await Apply(Entities("Remo", count: 2, reps: 10, weight: 60));
        var before = JsonSerializer.Serialize(await Rows());
        var sessions = await db.SesionesCaptura.CountAsync();
        var next = new AnalisisCaptura("Sentadilla 2 series segunda 8 con 80 RM",
            ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1),
            Entities("Sentadilla", count: 2, reps: 8, weight: 80) with { Series = [new(2, IsOneRepMax: true)] }, null);
        var first = new AnalisisCaptura("Press de banca una serie 12 con 40 drop set 8 con 10",
            ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1),
            Entities(count: 1, reps: 12, weight: 40) with { Observations = "Drop set 8 con 10" }, null,
            FollowingCaptures: [next]);

        var response = await service.AplicarTextoAsync(studentId, first, now.AddSeconds(1), default);

        Assert.True(response.PreserveDraft);
        Assert.False(response.Accepted);
        Assert.Equal(before, JsonSerializer.Serialize(await Rows()));
        Assert.Equal(sessions, await db.SesionesCaptura.CountAsync());
        Assert.Empty(await db.AclaracionesPendientes.ToListAsync());
    }
}
