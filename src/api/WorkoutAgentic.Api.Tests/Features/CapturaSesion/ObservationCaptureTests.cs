using System.Net.Http;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Nlu;
using WorkoutAgentic.Api.Features.PlanillaApi;

namespace WorkoutAgentic.Api.Tests.Features.CapturaSesion;

public sealed partial class SeriesCaptureTests
{
    private const string ShoulderNote = "Sentí un leve tirón en el hombro derecho";
    private const string ForearmNote = "Sentí un leve tirón en el antebrazo izquierdo";

    [Fact]
    public async Task Capture_ObservationWithoutOrdinal_UpdatesAllSeriesOfLastExerciseOnly()
    {
        await Apply(Entities("Remo", count: 2, reps: 12, weight: 30));
        await Apply(Entities(count: 4, reps: 10, weight: 40) with { Comments = "efectiva" });
        var before = await Rows();
        var preserved = before.Select(ObservationIndependentValues).ToArray();
        var nextOrdinal = (await db.SesionesCaptura.SingleAsync()).OrdenSerieSiguiente;

        var result = await Apply(Entities(null) with { Observations = ShoulderNote });

        var after = await Rows();
        Assert.Equal(preserved, after.Select(ObservationIndependentValues));
        Assert.All(after.Take(2), row => Assert.Null(row.Observations));
        Assert.All(after.Skip(2), row => Assert.Equal(ShoulderNote, row.Observations));
        Assert.Contains("4 series de Press de banca", result.MensajeAlumno);
        Assert.Equal(nextOrdinal, (await db.SesionesCaptura.SingleAsync()).OrdenSerieSiguiente);
    }

    [Fact]
    public async Task Capture_ObservationNamesEarlierExercise_UpdatesAllItsSeriesAndKeepsLastExercise()
    {
        await Apply(Entities("Press inclinado con mancuernas", count: 4, reps: 12, weight: 20));
        await Apply(Entities(count: 4, reps: 8, weight: 60));
        await Apply(Entities("press  inclinado con mancuernas") with { Observations = ForearmNote });
        // Updating an earlier exercise must not move the destination of the next unnamed note.
        await Apply(Entities(null) with { Observations = ShoulderNote });

        var rows = await Rows();
        Assert.Equal(8, rows.Count);
        Assert.All(rows.Take(4), row => Assert.Equal(ForearmNote, row.Observations));
        Assert.All(rows.Skip(4), row => Assert.Equal(ShoulderNote, row.Observations));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Capture_ObservationWithOrdinalAtEnd_UpdatesOnlyThirdSeries(bool legacyRoot)
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        var update = legacyRoot
            ? Entities(null) with { SerieOrdinal = 3, Observations = ShoulderNote }
            : Entities(null) with { Series = [new(3, Observations: ShoulderNote)] };

        await Apply(update);

        var row = Assert.Single(await Rows(), row => row.Observations is not null);
        Assert.Equal(3, row.NroSerie);
        Assert.Equal(ShoulderNote, row.Observations);
    }

    [Fact]
    public async Task Capture_ObservationAcrossContinuedBatches_IncludesEarlierSeriesOfLastExercise()
    {
        await Apply(Entities(count: 2, reps: 10, weight: 40));
        await Apply(Entities(count: 2, reps: 8, weight: 60));
        await Apply(Entities(null) with { Observations = "Sin molestias" });
        await Apply(Entities(null) with { Series = [new(1, Observations: ShoulderNote), new(3, Observations: ForearmNote)] });

        Assert.Equal(new[] { ShoulderNote, "Sin molestias", ForearmNote, "Sin molestias" },
            (await Rows()).Select(row => row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationWithEqualCreationTimes_UsesLastCreatedExercise()
    {
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 40));
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        var rows = await Rows();
        foreach (var row in rows) row.CreadoUtc = now;
        await db.SaveChangesAsync();

        await Apply(Entities(null) with { Observations = ShoulderNote });

        rows = await Rows();
        Assert.All(rows.Take(2), row => Assert.Null(row.Observations));
        Assert.All(rows.Skip(2), row => Assert.Equal(ShoulderNote, row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationForUnknownExercise_AsksWithoutFallingBackOrCreatingRows()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));

        var result = await Apply(Entities("Press inclinado con mancuernas") with { Observations = ForearmNote });

        Assert.Contains("¿De qué ejercicio se trata?", result.MensajeAlumno);
        Assert.Equal(4, (await Rows()).Count);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationMatchesTwoVariants_AsksWhichExerciseWithoutChanges()
    {
        await Apply(Entities("Press", count: 2, reps: 10, weight: 40) with { EjercicioNormalizado = "Press de banca" });
        await Apply(Entities("Press", count: 2, reps: 10, weight: 40) with { EjercicioNormalizado = "Press inclinado" });

        var result = await Apply(Entities("Press") with { Observations = ShoulderNote });

        Assert.Contains("¿De qué ejercicio se trata?", result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationMissingOneOrdinal_DoesNotApplyAnyNote()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));

        var result = await Apply(Entities(null) with
        {
            Series = [new(3, Observations: ShoulderNote), new(5, Observations: ForearmNote)],
        });

        Assert.Contains("No veo la serie 5", result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationWithoutRows_ExplainsThatAnExerciseMustBeLoadedFirst()
    {
        var result = await Apply(Entities(null) with { Observations = ShoulderNote });

        Assert.Contains("No hay series cargadas", result.MensajeAlumno);
        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task Capture_ObservationWithUnresolvedExercise_AsksWithoutConsumingPendingQuestion()
    {
        await Apply(Entities("Press", count: 4, reps: 10, weight: 40) with { CampoAclarar = "ejercicio" });

        var result = await Apply(Entities(null) with { Observations = ShoulderNote });

        Assert.Contains("¿De qué ejercicio se trata?", result.MensajeAlumno);
        Assert.Equal(0, (await db.AclaracionesPendientes.SingleAsync()).Reintento);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Theory]
    [InlineData("serie", "¿A qué series corresponden las observaciones?")]
    [InlineData("valor_exacto", "¿Qué observación querés agregar a la serie 4?")]
    public async Task Capture_ObservationNeedsClarification_DoesNotChangeAnyRow(string field, string question)
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));

        var result = await Apply(Entities(null) with
        {
            Observations = ShoulderNote, CampoAclarar = field, PreguntaAclarar = question,
        });

        Assert.Equal(question, result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationWithOtherUnscopedData_DoesNotBroadcastWeightOrComments()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));

        await Apply(Entities(null, weight: 99) with { Observations = ShoulderNote, Comments = "efectiva" });

        Assert.All(await Rows(), row =>
        {
            Assert.Null(row.Observations);
            Assert.Null(row.Comments);
            Assert.Equal(40, row.PesoKg);
        });
    }

    [Fact]
    public async Task Capture_ObservationAfterClosure_ReopensSessionAndUpdatesNotes()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        var session = await db.SesionesCaptura.SingleAsync();
        session.Estado = EstadoSesionCaptura.Lista;
        await db.SaveChangesAsync();

        await Apply(Entities(null) with { Observations = ShoulderNote });

        Assert.Equal(EstadoSesionCaptura.EnCurso, (await db.SesionesCaptura.SingleAsync()).Estado);
        Assert.All(await Rows(), row => Assert.Equal(ShoulderNote, row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationDuringInactivityPause_RequiresResumeWithoutChangingRows()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        now = now.AddHours(3);

        var result = await Apply(Entities(null) with { Observations = ShoulderNote });

        Assert.Contains("seguir", result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationWithDuplicateSeriesNumber_DoesNotGuessWhichRow()
    {
        await Apply(Entities(count: 2, reps: 10, weight: 40));
        await Apply(Entities("Remo", count: 2, reps: 10, weight: 30));
        await Apply(Entities(count: 2, reps: 10, weight: 40));

        var result = await Apply(Entities(null) with { Series = [new(1, Observations: ShoulderNote)] });

        Assert.Contains("más de una serie 1", result.MensajeAlumno);
        Assert.All(await Rows(), row => Assert.Null(row.Observations));
    }

    [Fact]
    public async Task Capture_ObservationSavedBeforeConfirmation_IsFrozenAndNotModifiedByLaterNotes()
    {
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        await Apply(Entities(null) with { Observations = ShoulderNote });
        await new PlanillaMutaciones(db).ConfirmarAsync(studentId, default);

        await Apply(Entities(null) with { Observations = ForearmNote });

        Assert.All(await db.PlanillasFilas.ToListAsync(), row => Assert.Equal(ShoulderNote, row.Observations));
        Assert.Equal(4, await db.RegistrosParciales.CountAsync());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Press inclinado con mancuernas", null)]
    [InlineData(null, 3)]
    public async Task Capture_ObservationProviderContract_ParsesAndAppliesExpectedScope(string? exercise, int? ordinal)
    {
        await Apply(Entities("Press inclinado con mancuernas", count: 4, reps: 12, weight: 20));
        await Apply(Entities(count: 4, reps: 10, weight: 40));
        var note = exercise is null ? ShoulderNote : ForearmNote;
        var output = JsonSerializer.Serialize(new
        {
            intent = "CARGA_SERIE", confianza = 1,
            ejercicio = exercise, ejercicio_normalizado = exercise, cantidad_series = (int?)null,
            serie = (int?)null, observaciones = ordinal is null ? note : null,
            series = ordinal is { } number ? new[] { new { serie = number, observaciones = note } } : null,
        });
        using var http = new HttpClient(new NluResponseHandler(output));
        var nlu = new GeminiNlu(http, Options.Create(new GeminiOptions { ApiKey = "test" }), NullLogger<GeminiNlu>.Instance);
        var pipeline = new CapturaTextoNlu(nlu, nlu, NullLogger<CapturaTextoNlu>.Instance);
        var text = $"Observaciones {exercise}. {note}" + (ordinal is { } n ? $" en la serie {n}" : "");

        var analysis = await pipeline.AnalizarTextoAsync(text, default);
        await service.AplicarTextoAsync(studentId, analysis!, now.AddSeconds(1), default);

        var targets = (await Rows()).Where(row => row.Observations is not null).ToList();
        Assert.Equal(ordinal is null ? 4 : 1, targets.Count);
        Assert.All(targets, row =>
        {
            Assert.Equal(exercise ?? "Press de banca", row.EjercicioCanonico);
            Assert.Equal(note, row.Observations);
            if (ordinal is not null) Assert.Equal(ordinal, row.NroSerie);
        });
    }

    private static string ObservationIndependentValues(RegistroParcial row) => JsonSerializer.Serialize(new
    {
        row.Id, row.SesionId, row.EjercicioId, row.EjercicioCrudo, row.EjercicioCanonico,
        row.NroSerie, row.Reps, row.PesoKg, row.Unidad, row.TiempoSeg, row.IsOneRepMax,
        row.Comments, row.CreadoUtc, row.PendienteAclaracion, row.DescripcionPendiente,
    });
}
