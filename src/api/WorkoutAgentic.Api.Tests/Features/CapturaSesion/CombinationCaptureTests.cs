using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.CapturaSesion;

public sealed partial class SeriesCaptureTests
{
    [Fact]
    public async Task Capture_RecordedEnumeratedSuperset_ParsesAndPersistsMainAndComplementPerRow()
    {
        // Respuesta real, con datos ficticios, del proveedor el 04/12/2026.
        const string output = """
            {
              "intent":"CARGA_EJERCICIO", "confianza":1,
              "ejercicio":"press de banca", "ejercicio_normalizado":"Press de banca",
              "serie":null, "cantidad_series":null, "repeticiones":null, "peso":null,
              "unidad":null, "tiempo_segundos":null, "descanso_segundos":null,
              "comentarios":null, "observaciones":null, "ultima_serie":null,
              "siguiente_ejercicio_texto":null, "series_enumeradas":true,
              "ejercicios_combinados":[
                {"ejercicio":"press de banca","carga_externa":true},
                {"ejercicio":"flexiones de brazos","carga_externa":false}
              ],
              "es_rm":null,
              "series":[
                {"serie":1,"repeticiones":10,"peso":30,"unidad":"kg","comentarios":null,"observaciones":"Superserie con 15 flexiones de brazos","es_rm":null},
                {"serie":2,"repeticiones":8,"peso":50,"unidad":"kg","comentarios":null,"observaciones":"Superserie con 12 flexiones de brazos","es_rm":null},
                {"serie":3,"repeticiones":6,"peso":70,"unidad":"kg","comentarios":null,"observaciones":"Superserie con 10 flexiones de brazos","es_rm":null}
              ],
              "aclarar":null
            }
            """;
        using var http = new HttpClient(new NluResponseHandler(output));
        var nlu = new GeminiNlu(http, Options.Create(new GeminiOptions { ApiKey = "test" }), NullLogger<GeminiNlu>.Instance);
        var pipeline = new CapturaTextoNlu(nlu, nlu, NullLogger<CapturaTextoNlu>.Instance);
        var analysis = await pipeline.AnalizarTextoAsync("press de banca súper serie con flexiones de brazos primera serie 10 repeticiones con 30 kg y 15 flexiones de brazos segunda serie 50 kg 8 repeticiones con 12 flexiones de brazos tercera serie 70 kg 6 repeticiones con 10 flexiones de brazos", default);

        var result = await service.AplicarTextoAsync(studentId, analysis!, now, default);

        Assert.True(result.Accepted);
        var rows = await Rows();
        Assert.Equal(new decimal?[] { 30, 50, 70 }, rows.Select(row => row.PesoKg));
        Assert.Equal(new int?[] { 10, 8, 6 }, rows.Select(row => row.Reps));
        Assert.All(rows, row => Assert.Equal("Press de banca", row.EjercicioCanonico));
        Assert.Equal(new[] { "Superserie con 15 flexiones de brazos", "Superserie con 12 flexiones de brazos", "Superserie con 10 flexiones de brazos" }, rows.Select(row => row.Observations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_CombinationLosesAComplementOrSeriesNote_RejectsAtomically(bool losesWholeNote)
    {
        var entities = Entities("Press de banca", count: 2) with
        {
            CombinedExercises = [new("Press de banca", true), new("Flexiones", false), new("Dominadas", false)],
            Series = [new(1, 12, 40, Observations: "Triserie con 15 flexiones y 6 dominadas"),
                new(2, 10, 50, Observations: losesWholeNote ? null : "Triserie con 10 flexiones")],
        };

        var response = await ApplyNamed(entities, "Press de banca triserie con Flexiones y Dominadas dos series primera serie press 12 con 40 kg 15 flexiones 6 dominadas segunda serie press 10 con 50 kg 10 flexiones 5 dominadas");

        Assert.False(response.Accepted);
        Assert.True(response.PreserveDraft);
        Assert.Empty(await Rows());
    }

    [Theory]
    [InlineData("súper serie")]
    [InlineData("super serie")]
    [InlineData("superserie")]
    public async Task Capture_ReportedSupersetWithEnumeratedSeries_CreatesOnlyMainExercise(string term)
    {
        var source = $"press de banca {term} con flexiones de brazos primera serie 12 repeticiones con 20 kg y 20 flexiones de brazos segunda serie 60 kg 8 repeticiones con 10 flexiones brazos tercera serie 80 kg 8 repeticiones con 10 flexiones de brazos";
        var entities = Entities("press de banca") with
        {
            CombinedExercises = [new("press de banca", true), new("flexiones de brazos", false)],
            SeriesFromOrdinals = true,
            Series = [new(1, 12, 20, Unidad.Kg, Observations: "Superserie con 20 flexiones de brazos"),
                new(2, 8, 60, Unidad.Kg, Observations: "Superserie con 10 flexiones de brazos"),
                new(3, 8, 80, Unidad.Kg, Observations: "Superserie con 10 flexiones de brazos")],
        };

        var response = await ApplyNamed(entities, source);

        Assert.True(response.Accepted);
        var rows = await Rows();
        Assert.Equal(new[] { 1, 2, 3 }, rows.Select(row => row.NroSerie));
        Assert.All(rows, row => Assert.Equal("press de banca", row.EjercicioCanonico));
        Assert.Equal(new int?[] { 12, 8, 8 }, rows.Select(row => row.Reps));
        Assert.Equal(new decimal?[] { 20, 60, 80 }, rows.Select(row => row.PesoKg));
        Assert.Equal(new[] { "Superserie con 20 flexiones de brazos", "Superserie con 10 flexiones de brazos", "Superserie con 10 flexiones de brazos" }, rows.Select(row => row.Observations));
    }

    [Fact]
    public async Task Capture_ThreeMembersStartingWithBodyweight_SelectsFirstExternalLoad()
    {
        var response = await ApplyNamed(Entities("Extensiones de tríceps en polea") with
        {
            CombinedExercises = [new("Flexiones de brazos", false), new("Extensiones de tríceps en polea", true), new("Press de banca con mancuernas", true)],
            SeriesFromOrdinals = true,
            Series = [new(1, 12, 30, Unidad.Kg, Observations: "Triserie con 20 flexiones de brazos y press de banca con mancuernas 10 repeticiones con 20 kg")],
        }, "Flexiones de brazos triserie con Extensiones de tríceps en polea y Press de banca con mancuernas, primera serie 20 flexiones, extensiones 12 con 30 kg y press 10 con 20 kg");

        Assert.True(response.Accepted);
        var row = Assert.Single(await Rows());
        Assert.Equal("Extensiones de tríceps en polea", row.EjercicioCanonico);
        Assert.Equal(12, row.Reps);
        Assert.Equal(30, row.PesoKg);
        Assert.Contains("20 flexiones", row.Observations);
        Assert.Contains("20 kg", row.Observations);
    }

    [Fact]
    public async Task Capture_BothExercisesWithExternalLoad_KeepsFirstAndNotesSecondMeasurements()
    {
        await ApplyNamed(Entities("Press inclinado con mancuernas", count: 2) with
        {
            CombinedExercises = [new("Press inclinado con mancuernas", true), new("Extensiones de tríceps en polea", true)],
            Series = [new(1, 12, 20, Unidad.Kg, Observations: "Superserie con extensiones de tríceps en polea 10 repeticiones con 40 kg"),
                new(2, 8, 24, Unidad.Kg, Observations: "Superserie con extensiones de tríceps en polea 8 repeticiones con 35 kg")],
        }, "Press inclinado con mancuernas superserie con Extensiones de tríceps en polea dos series primera serie press 12 con 20 kg y extensiones 10 con 40 kg segunda serie press 8 con 24 kg y extensiones 8 con 35 kg");

        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal("Press inclinado con mancuernas", row.EjercicioCanonico));
        Assert.Equal(new decimal?[] { 20, 24 }, rows.Select(row => row.PesoKg));
        Assert.Contains("40 kg", rows[0].Observations);
        Assert.Contains("35 kg", rows[1].Observations);
    }

    [Fact]
    public async Task Capture_AllBodyweight_UsesFirstWithoutInventingKilograms()
    {
        await ApplyNamed(Entities("Flexiones de brazos", count: 2) with
        {
            CombinedExercises = [new("Flexiones de brazos", false), new("dominadas sin lastre", false)],
            Series = [new(1, 15, Observations: "Superserie con 6 dominadas sin lastre"), new(2, 12, Observations: "Superserie con 5 dominadas sin lastre")],
        }, "Flexiones de brazos superserie con dominadas sin lastre dos series primera serie 15 flexiones y 6 dominadas segunda serie 12 flexiones y 5 dominadas");

        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => { Assert.Equal("Flexiones de brazos", row.EjercicioCanonico); Assert.Null(row.PesoKg); Assert.Equal(Unidad.PesoCorporal, row.Unidad); });
        Assert.Equal(new int?[] { 15, 12 }, rows.Select(row => row.Reps));
    }

    [Fact]
    public async Task Capture_EnumeratedBodyweightWithCommonUnit_CreatesThenUpdatesWithoutMixedFields()
    {
        var entities = Entities("Flexiones") with
        {
            CombinedExercises = [new("Flexiones", false), new("Dominadas", false)],
            SeriesFromOrdinals = true, Unidad = Unidad.PesoCorporal,
            Series = [new(1, 15, Observations: "Superserie con 6 dominadas"), new(2, 12, Observations: "Superserie con 5 dominadas")],
        };
        const string source = "Flexiones superserie con Dominadas primera serie 15 flexiones y 6 dominadas segunda serie 12 flexiones y 5 dominadas";
        Assert.True((await ApplyNamed(entities, source)).Accepted);
        Assert.True((await ApplyNamed(entities, source)).Accepted);

        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => { Assert.Null(row.PesoKg); Assert.Equal(Unidad.PesoCorporal, row.Unidad); });
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public async Task Capture_OrdinalEnumeration_RespectsSeriesLimit(int count, bool accepted)
    {
        var entities = Entities() with
        {
            SeriesFromOrdinals = true, Series = Enumerable.Range(1, count).Select(ordinal => new SeriesDetail(ordinal, 10, 20)).ToArray(),
        };
        var source = "Press de banca " + string.Join(", ", Enumerable.Range(1, count).Select(ordinal => $"serie {ordinal} 10 con 20"));

        Assert.Equal(accepted, (await ApplyNamed(entities, source)).Accepted);
        Assert.Equal(accepted ? count : 0, (await Rows()).Count);
    }

    [Fact]
    public async Task Capture_TrisetWithTwoMembers_ReportsIncompleteCombinationAndUsesOneExerciseBlock()
    {
        var response = await ApplyNamed(Entities("Press de banca", count: 2, reps: 12, weight: 40) with
        {
            CombinedExercises = [new("Press de banca", true), new("flexiones de brazos", false)],
            Observations = "Triserie con 10 flexiones de brazos",
        }, "Press de banca triserie con flexiones de brazos dos series de 12 con 40 kg y 10 flexiones de brazos");

        Assert.True(response.Accepted);
        Assert.Contains("Dictaste triserie pero mencionaste dos ejercicios, así que te cargué dos ejercicios.", response.MensajeAlumno);
        Assert.Contains("complemento en Observaciones", response.MensajeAlumno);
        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.Single(rows.Select(row => row.EjercicioCanonico).Distinct());
    }

    [Theory]
    [InlineData("wrong_primary")]
    [InlineData("unknown_category")]
    [InlineData("wrong_order")]
    [InlineData("invented_member")]
    [InlineData("too_many")]
    [InlineData("duplicate")]
    [InlineData("wrong_unit")]
    public async Task Capture_InvalidCombination_DoesNotWriteAnyRows(string defect)
    {
        var members = new List<CombinationExercise> { new("Flexiones", false), new("Remo con barra", true), new("Press inclinado", true) };
        var entities = Entities("Remo con barra", count: 1, reps: 10, weight: 40) with
        {
            CombinedExercises = members, Observations = "Triserie con 15 flexiones y press inclinado 12 con 20 kg",
        };
        if (defect == "wrong_primary") entities = entities with { EjercicioTexto = "Flexiones", EjercicioNormalizado = "Flexiones" };
        if (defect == "unknown_category") members[0] = members[0] with { ExternalLoad = null };
        if (defect == "wrong_order") members.Reverse();
        if (defect == "invented_member") members[2] = new("Curl de bíceps", true);
        if (defect == "too_many") members.Add(new("Sentadilla", true));
        if (defect == "duplicate") members[2] = members[1];
        if (defect == "wrong_unit") entities = entities with { Unidad = Unidad.PesoCorporal };

        var response = await ApplyNamed(entities, "Flexiones triserie con Remo con barra y Press inclinado una serie 15 flexiones remo 10 con 40 kg press 12 con 20 kg");

        Assert.False(response.Accepted);
        Assert.True(response.PreserveDraft);
        Assert.Empty(await Rows());
        Assert.Empty(await db.SesionesCaptura.ToListAsync());
    }

    [Fact]
    public async Task Capture_CombinationWithTwoDifferentGrips_ProtectsOnlyPrincipalIdentity()
    {
        const string first = "Jalón al pecho con agarre supino";
        const string second = "Jalón al pecho con agarre prono";
        var response = await ApplyNamed(Entities(first, count: 1, reps: 10, weight: 50) with
        {
            EjercicioNormalizado = "Jalón al pecho", CombinedExercises = [new(first, true), new(second, true)],
            Observations = "Superserie con jalón al pecho con agarre prono 8 repeticiones con 40 kg",
        }, $"{first} superserie con {second} una serie supino 10 repeticiones con 50 kg y prono 8 repeticiones con 40 kg");

        Assert.True(response.Accepted);
        Assert.Equal(first, Assert.Single(await Rows()).EjercicioCanonico);
    }

    [Theory]
    [InlineData("Press inclinado", "Press inclinado con barra")]
    [InlineData("Press inclinado con mancuernas", "Press inclinado")]
    [InlineData("Press inclinado con mancuernas", "Press inclinado en polea")]
    public async Task Capture_CombinationNormalizationInventsOrLosesEquipment_PreservesVerifiedLiteral(string raw, string normalized)
    {
        var response = await ApplyNamed(Entities(raw, count: 1, reps: 12, weight: 20) with
        {
            EjercicioNormalizado = normalized, CombinedExercises = [new(raw, true), new("Flexiones", false)],
            Observations = "Superserie con 15 flexiones",
        }, $"{raw} superserie con Flexiones una serie 12 con 20 kg y 15 flexiones");

        Assert.True(response.Accepted);
        Assert.Equal(raw, Assert.Single(await Rows()).EjercicioCanonico);
    }

    [Fact]
    public async Task Capture_EnumerationCreatesNewExerciseThenUpdatesSameOrdinals_PreservesExistingNotes()
    {
        var entities = Entities() with
        {
            SeriesFromOrdinals = true,
            Series = [new(1, 12, 40, Observations: "Nota anterior"), new(2, 10, 50)],
        };
        await ApplyNamed(entities, "Press de banca primera serie 12 con 40 segunda serie 10 con 50");
        var response = await ApplyNamed(entities with
        {
            Series = [new(1, 10, 45, Observations: "Nota nueva"), new(2, 8, 55)],
        }, "Press de banca primera serie 10 con 45 segunda serie 8 con 55");

        Assert.True(response.Accepted);
        var rows = await Rows();
        Assert.Equal(new[] { 1, 2 }, rows.Select(row => row.NroSerie));
        Assert.Equal(new decimal?[] { 45, 55 }, rows.Select(row => row.PesoKg));
        Assert.Equal("Nota anterior", rows[0].Observations);
        Assert.Equal(3, (await db.SesionesCaptura.SingleAsync()).OrdenSerieSiguiente);
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("duplicate")]
    [InlineData("starts_at_two")]
    [InlineData("also_quantity")]
    [InlineData("no_source_ordinals")]
    [InlineData("explicit_update")]
    public async Task Capture_InvalidOrdinalEnumeration_DoesNotInventOrCreateRows(string defect)
    {
        var entities = Entities() with { SeriesFromOrdinals = true, Series = [new(1, 12, 40), new(2, 10, 50)] };
        var source = "Press de banca primera serie 12 con 40 segunda serie 10 con 50";
        if (defect == "gap") entities = entities with { Series = [new(1, 12, 40), new(3, 10, 50)] };
        if (defect == "duplicate") entities = entities with { Series = [new(1, 12, 40), new(1, 10, 50)] };
        if (defect == "starts_at_two") entities = entities with { Series = [new(2, 10, 50)] };
        if (defect == "also_quantity") entities = entities with { CantidadSeries = 2 };
        if (defect == "no_source_ordinals") source = "Press de banca 12 con 40 y 10 con 50";
        if (defect == "explicit_update") source = "Actualizá " + source;

        var response = await ApplyNamed(entities, source);

        Assert.False(response.Accepted);
        Assert.True(response.PreserveDraft);
        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task Capture_PausedSession_DoesNotReportThatAnIncompleteTrisetWasLoaded()
    {
        await Apply(Entities(count: 1, reps: 10, weight: 40));
        var current = await db.SesionesCaptura.SingleAsync();
        current.Estado = EstadoSesionCaptura.Expirada;
        await db.SaveChangesAsync();
        var before = JsonSerializer.Serialize(await Rows());

        var response = await ApplyNamed(Entities("Remo", count: 1, reps: 10, weight: 40) with
        {
            CombinedExercises = [new("Remo", true), new("flexiones", false)], Observations = "Triserie con 10 flexiones",
        }, "Remo triserie con flexiones una serie 10 con 40 kg y 10 flexiones");

        Assert.False(response.Accepted);
        Assert.DoesNotContain("te cargué", response.MensajeAlumno);
        Assert.Equal(before, JsonSerializer.Serialize(await Rows()));
    }
}
