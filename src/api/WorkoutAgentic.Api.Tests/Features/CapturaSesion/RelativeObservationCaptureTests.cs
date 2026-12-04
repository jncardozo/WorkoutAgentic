using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.CapturaSesion;

public sealed partial class SeriesCaptureTests
{
    private const string InclinedDumbbellPress = "Press de banca inclinado con mancuernas";
    private const string DropSetNote = "Realicé un drop set con ocho repeticiones y 40 kilos por lado";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(31)]
    public async Task Capture_LastSeriesOfEarlierExercise_ResolvesActualMaximumAcrossBatches(int count)
    {
        await LoadObservationExercise(count);
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 30));
        var unchanged = (await Rows()).Select(ObservationIndependentValues).ToArray();

        await ApplyNamed(Entities(InclinedDumbbellPress) with { TargetsLastSeries = true, Observations = DropSetNote },
            $"{InclinedDumbbellPress}, observaciones en la última serie {DropSetNote}");

        var rows = await Rows();
        var target = Assert.Single(rows, row => row.Observations is not null);
        Assert.Equal(InclinedDumbbellPress, target.EjercicioCanonico);
        Assert.Equal(count, target.NroSerie);
        Assert.Equal(DropSetNote, target.Observations);
        Assert.Equal(unchanged, rows.Select(ObservationIndependentValues));
    }

    [Fact]
    public async Task Capture_LastSeriesWithoutExercise_UsesLastCreatedExercise()
    {
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 30));
        await LoadObservationExercise(6);

        await ApplyNamed(Entities(null) with { TargetsLastSeries = true, Observations = DropSetNote },
            $"Observaciones en la última serie: {DropSetNote}");

        var target = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal(InclinedDumbbellPress, target.EjercicioCanonico);
        Assert.Equal(6, target.NroSerie);
    }

    [Theory]
    [InlineData("primera serie", 1)]
    [InlineData("serie número dos", 2)]
    [InlineData("serie tres", 3)]
    [InlineData("cuarta serie", 4)]
    [InlineData("quinta serie", 5)]
    [InlineData("sexta serie", 6)]
    [InlineData("serie 12", 12)]
    public async Task Capture_ExplicitObservationOrdinal_TargetsThatNumberEvenWhenItIsNotLast(string selector, int ordinal)
    {
        await LoadObservationExercise(12);
        await ApplyNamed(Entities(null) with { SerieOrdinal = ordinal, Observations = DropSetNote },
            $"Observaciones en la {selector}: {DropSetNote}");
        var target = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal(ordinal, target.NroSerie);
    }

    [Fact]
    public async Task Capture_GlobalObservation_FillsOnlyEmptyRowsWithoutReplacingPriorNotes()
    {
        await LoadObservationExercise(6);
        var rows = await Rows();
        rows[0].Observations = "Observación anterior de la primera serie";
        rows[3].Observations = "Observación anterior de la cuarta serie";
        await db.SaveChangesAsync();

        var result = await Apply(Entities(null) with { Observations = "Nueva observación general" });

        rows = await Rows();
        Assert.Equal("Observación anterior de la primera serie", rows[0].Observations);
        Assert.Equal("Observación anterior de la cuarta serie", rows[3].Observations);
        Assert.All(rows.Where(row => row.NroSerie is not (1 or 4)), row => Assert.Equal("Nueva observación general", row.Observations));
        Assert.Contains("Conservé", result.MensajeAlumno);
        Assert.Contains("4 series", result.MensajeAlumno);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_ExistingTargetObservation_PreservesItWithoutRedirectingNoteToOtherRows(bool last)
    {
        await LoadObservationExercise(6);
        var rows = await Rows();
        rows[5].Observations = "Observación original";
        await db.SaveChangesAsync();
        var original = JsonSerializer.Serialize(await Rows());
        var command = Entities(null) with { Observations = DropSetNote,
            SerieOrdinal = last ? null : 6, TargetsLastSeries = last ? true : null };

        var result = await ApplyNamed(command, last ? "Observaciones en la última serie: drop set" : "Observaciones en la sexta serie: drop set");

        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
        Assert.True(result.PreserveDraft);
        Assert.Contains("Conservé", result.MensajeAlumno);
    }

    [Fact]
    public async Task Capture_MultipleObservationTargets_PreservesOccupiedRowsAndFillsEmptyDestinations()
    {
        await LoadObservationExercise(6);
        var rows = await Rows(); rows[1].Observations = "Anterior"; await db.SaveChangesAsync();

        await Apply(Entities(null) with { Series = [new(2, Observations: "Nueva"), new(4, Observations: "Nueva")] });

        rows = await Rows();
        Assert.Equal("Anterior", rows[1].Observations); Assert.Equal("Nueva", rows[3].Observations);
        Assert.All(rows.Where(row => row.NroSerie is not (2 or 4)), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_LastSeriesAndContradictoryExplicitOrdinal_RequestsClarificationWithoutChanges()
    {
        await LoadObservationExercise(6);
        var result = await ApplyNamed(Entities(null) with { TargetsLastSeries = true, SerieOrdinal = 4, Observations = DropSetNote },
            "Observaciones en la cuarta y última serie: drop set");
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
        Assert.True(result.PreserveDraft);
        Assert.Contains("es la 6", result.MensajeAlumno);
    }

    [Fact]
    public async Task Capture_LastSeriesWithDuplicateHighestOrdinal_DoesNotPickAnArbitraryRow()
    {
        await LoadObservationExercise(6);
        var rows = await Rows(); rows[4].NroSerie = 6; await db.SaveChangesAsync();

        var result = await ApplyNamed(Entities(null) with { TargetsLastSeries = true, Observations = DropSetNote },
            "Observaciones en la última serie: drop set");

        Assert.True(result.PreserveDraft);
        Assert.Contains("más de una serie 6", result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_ObservationWithMisinterpretedTrainingData_DoesNotApplyRepsWeightsOrNewRows(bool mistakenBatch)
    {
        await LoadObservationExercise(6);
        var original = JsonSerializer.Serialize(await Rows());

        var result = await ApplyNamed(Entities(InclinedDumbbellPress, count: mistakenBatch ? 1 : null, reps: 8, weight: 40)
            with { SerieOrdinal = mistakenBatch ? null : 6, Observations = DropSetNote },
            $"{InclinedDumbbellPress}, observaciones en la sexta serie {DropSetNote}");

        Assert.True(result.PreserveDraft);
        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
    }

    [Fact]
    public async Task Capture_ProviderGuessesNumericOrdinalForLastSeries_RejectsInsteadOfChangingWrongRow()
    {
        await LoadObservationExercise(6);
        var result = await ApplyNamed(Entities(null) with { SerieOrdinal = 1, Observations = DropSetNote },
            "Observaciones en la última serie: drop set");
        Assert.True(result.PreserveDraft);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_LastReferenceWithProviderIndexOne_UsesActualLastInsteadOfProviderIndex(bool rootOrdinal)
    {
        await LoadObservationExercise(6);
        var entities = Entities(null) with { TargetsLastSeries = true,
            SerieOrdinal = rootOrdinal ? 1 : null, Observations = rootOrdinal ? DropSetNote : null,
            Series = rootOrdinal ? null : [new(1, Observations: DropSetNote)] };

        await ApplyNamed(entities, $"Observaciones en la última serie: {DropSetNote}");

        var target = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal(6, target.NroSerie);
        Assert.Equal(DropSetNote, target.Observations);
    }

    [Fact]
    public async Task Capture_LastSeriesProviderContract_ParsesRelativeSelectorWithoutInventingNumber()
    {
        await LoadObservationExercise(6);
        await Apply(Entities("Remo", count: 2, reps: 12, weight: 30));
        var output = JsonSerializer.Serialize(new
        {
            intent = "CARGA_SERIE", confianza = 1, ejercicio = InclinedDumbbellPress,
            ejercicio_normalizado = InclinedDumbbellPress, ultima_serie = true,
            observaciones = DropSetNote, serie = (int?)null, series = (object?)null,
        });
        using var http = new HttpClient(new NluResponseHandler(output));
        var nlu = new GeminiNlu(http, Options.Create(new GeminiOptions { ApiKey = "test" }), NullLogger<GeminiNlu>.Instance);
        var pipeline = new CapturaTextoNlu(nlu, nlu, NullLogger<CapturaTextoNlu>.Instance);
        var analysis = await pipeline.AnalizarTextoAsync($"{InclinedDumbbellPress}, observaciones en la última serie {DropSetNote}", default);

        await service.AplicarTextoAsync(studentId, analysis!, now.AddSeconds(1), default);

        Assert.True(analysis!.Entidades!.TargetsLastSeries);
        Assert.Null(analysis.Entidades.SerieOrdinal);
        var target = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal(6, target.NroSerie); Assert.Equal(InclinedDumbbellPress, target.EjercicioCanonico);
        Assert.Equal(12, target.Reps); Assert.Equal(20, target.PesoKg);
    }

    private async Task LoadObservationExercise(int count)
    {
        while (count > 0)
        {
            var batch = Math.Min(count, 30);
            await Apply(Entities(InclinedDumbbellPress, count: batch, reps: 12, weight: 20));
            count -= batch;
        }
    }

    [Fact]
    public async Task Capture_NamedObservationWithLostExerciseEntity_DoesNotFallBackToLastExercise()
    {
        await LoadObservationExercise(6);
        await Apply(Entities("Remo", count: 2, reps: 12, weight: 30));

        var response = await ApplyNamed(Entities(null) with { Observations = DropSetNote, TargetsLastSeries = true },
            $"{InclinedDumbbellPress}, observaciones en la última serie: {DropSetNote}");

        Assert.True(response.PreserveDraft);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Theory]
    [InlineData("Observación")]
    [InlineData("Observaciones")]
    public async Task Capture_ObservationKeywordWithoutNote_DoesNotStoreTheKeywordAsObservation(string keyword)
    {
        await LoadObservationExercise(6);
        var response = await ApplyNamed(Entities(null) with { Observations = keyword }, keyword);
        Assert.True(response.PreserveDraft);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_NewBatchSpecificObservation_OverridesIncomingDefaultButLaterCapturesPreserveIt()
    {
        await Apply(Entities(count: 2, reps: 12, weight: 20) with
        {
            Observations = "Nota general del alta", Series = [new(1, Observations: "Nota específica del alta")],
        });
        var rows = await Rows();
        Assert.Equal("Nota específica del alta", rows[0].Observations);
        Assert.Equal("Nota general del alta", rows[1].Observations);

        await Apply(Entities(null) with { Series = [new(1, Reps: 8, Observations: "Nota posterior")] });

        rows = await Rows();
        Assert.Equal(8, rows[0].Reps);
        Assert.Equal("Nota específica del alta", rows[0].Observations);
        Assert.Equal("Nota general del alta", rows[1].Observations);
    }
}
