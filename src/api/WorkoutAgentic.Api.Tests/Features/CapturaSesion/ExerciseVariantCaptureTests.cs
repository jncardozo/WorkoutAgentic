using System.Text.Json;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.CapturaSesion;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.CapturaSesion;

public sealed partial class SeriesCaptureTests
{
    private const string SupinatedPulldown = "Jalón al pecho con agarre supino";
    private const string PronatedPulldown = "Jalón al pecho con agarre prono";

    [Theory]
    [InlineData(false, "Jalón al pecho")]
    [InlineData(true, "Jalón al pecho")]
    [InlineData(false, SupinatedPulldown)]
    [InlineData(false, null)]
    public async Task Capture_DifferentGripsWithLossyNormalizedName_CreatesSeparateBatches(bool reverse, string? normalized)
    {
        var first = reverse ? PronatedPulldown : SupinatedPulldown;
        var second = reverse ? SupinatedPulldown : PronatedPulldown;
        await ApplyNamed(Entities(first, count: 4) with
        {
            EjercicioNormalizado = normalized ?? first,
            Series = [new(1, 12, 20, Comments: "aproximación"), new(2, 10, 40, Comments: "aproximación"),
                new(3, 10, 20, Comments: "efectiva"), new(4, 8, 100, Comments: "efectiva")],
        });
        var original = JsonSerializer.Serialize(await Rows());

        await ApplyNamed(Entities(second, count: 2) with
        {
            EjercicioNormalizado = normalized ?? second,
            Series = [new(1, 10, 100, Comments: "aproximación"), new(2, 12, 115, Comments: "efectiva")],
        });

        var rows = await Rows();
        Assert.Equal(6, rows.Count);
        Assert.Equal(original, JsonSerializer.Serialize(rows.Take(4)));
        Assert.All(rows.Take(4), row => Assert.Equal(first, row.EjercicioCanonico));
        Assert.All(rows.Skip(4), row => Assert.Equal(second, row.EjercicioCanonico));
        Assert.Equal(new[] { 1, 2 }, rows.Skip(4).Select(row => row.NroSerie));
        Assert.Equal(new int?[] { 10, 12 }, rows.Skip(4).Select(row => row.Reps));
        Assert.Equal(new decimal?[] { 100, 115 }, rows.Skip(4).Select(row => row.PesoKg));
    }

    [Fact]
    public async Task Capture_NamedPronatedUpdateWithWrongNormalizedName_DoesNotUpdateSupinatedRows()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20));
        var original = JsonSerializer.Serialize(await Rows());

        var result = await ApplyNamed(Entities(PronatedPulldown) with
        {
            EjercicioNormalizado = SupinatedPulldown, Series = [new(1, 10, 100)],
        });

        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
        Assert.Contains(PronatedPulldown, result.MensajeAlumno);
        Assert.True(result.PreserveDraft);
    }

    [Fact]
    public async Task Capture_GripOmittedFromBothExtractedNames_RequestsClarificationWithoutChanges()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20));
        var original = JsonSerializer.Serialize(await Rows());
        var activity = (await db.SesionesCaptura.FindAsync((await Rows())[0].SesionId))!.UltimaActividadUtc;

        var result = await ApplyNamed(Entities("Jalón al pecho", count: 2, reps: 10, weight: 100),
            $"{PronatedPulldown}, dos series de diez repeticiones con cien kilogramos");

        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
        Assert.Equal(activity, (await db.SesionesCaptura.FindAsync((await Rows())[0].SesionId))!.UltimaActividadUtc);
        Assert.True(result.PreserveDraft);
        Assert.Contains("agarre", result.MensajeAlumno);
    }

    [Fact]
    public async Task Capture_GripChangedInBothExtractedNames_RejectsInsteadOfApplyingWrongExercise()
    {
        var result = await ApplyNamed(Entities(SupinatedPulldown, count: 2, reps: 10, weight: 100),
            $"{PronatedPulldown}, dos series de diez repeticiones con cien kilogramos");
        Assert.Empty(await Rows());
        Assert.True(result.PreserveDraft);
    }

    [Fact]
    public async Task Capture_NamedUpdateWithBothGripsPresent_OnlyUpdatesRequestedGrip()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20));
        await ApplyNamed(Entities(PronatedPulldown, count: 2, reps: 12, weight: 40));
        var original = JsonSerializer.Serialize((await Rows()).Take(4));

        await ApplyNamed(Entities(PronatedPulldown) with
        {
            EjercicioNormalizado = SupinatedPulldown, Series = [new(1, 10, 100)],
        });

        var rows = await Rows();
        Assert.Equal(original, JsonSerializer.Serialize(rows.Take(4)));
        Assert.Equal(10, rows[4].Reps); Assert.Equal(100, rows[4].PesoKg);
        Assert.Equal(12, rows[5].Reps); Assert.Equal(40, rows[5].PesoKg);
    }

    [Fact]
    public async Task Capture_SameGripWithEquivalentNormalizedName_ContinuesOnlyThatExercise()
    {
        await ApplyNamed(Entities("jalón al pecho agarre en supinación", count: 2, reps: 12, weight: 20)
            with { EjercicioNormalizado = SupinatedPulldown });
        await ApplyNamed(Entities("JALÓN AL PECHO CON AGARRE SUPINO", count: 2, reps: 10, weight: 40)
            with { EjercicioNormalizado = SupinatedPulldown });
        var rows = await Rows();
        Assert.Equal(new[] { 1, 2, 3, 4 }, rows.Select(row => row.NroSerie));
        Assert.All(rows, row => Assert.Equal(SupinatedPulldown, row.EjercicioCanonico));
    }

    [Theory]
    [InlineData("Jalón al pecho con agarre neutro")]
    [InlineData("Curl de bíceps con agarre prono")]
    public async Task Capture_ExplicitGripWithoutNormalizedQualifier_PreservesLiteralName(string exercise)
    {
        await ApplyNamed(Entities(exercise, count: 2, reps: 10, weight: 20)
            with { EjercicioNormalizado = "Ejercicio sin variante" });
        Assert.All(await Rows(), row => Assert.Equal(exercise, row.EjercicioCanonico));
    }

    [Fact]
    public async Task Capture_GripMentionedOnlyInObservations_DoesNotChangeExerciseIdentity()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20));
        await ApplyNamed(Entities(PronatedPulldown, count: 2, reps: 12, weight: 40));
        const string note = "En el agarre supino usé otra máquina";

        await ApplyNamed(Entities(null) with { Observations = note }, $"Observaciones: {note}");

        var rows = await Rows();
        Assert.All(rows.Take(4), row => Assert.Null(row.Observations));
        Assert.All(rows.Skip(4), row => { Assert.Equal(PronatedPulldown, row.EjercicioCanonico); Assert.Equal(note, row.Observations); });
    }

    [Fact]
    public async Task Capture_HistoricalCollapsedNames_RequestsClarificationInsteadOfUpdatingBothGrips()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20));
        await ApplyNamed(Entities(PronatedPulldown, count: 2, reps: 12, weight: 40));
        foreach (var row in await Rows()) row.EjercicioCanonico = "Jalón al pecho";
        await db.SaveChangesAsync();
        var original = JsonSerializer.Serialize(await Rows());

        var response = await ApplyNamed(Entities("Jalón al pecho") with { Observations = "Buen control" },
            "Observaciones de jalón al pecho: buen control");

        Assert.True(response.PreserveDraft);
        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
    }

    private Task<CapturaRespuesta> ApplyNamed(EntidadesNlu entities, string? text = null)
    {
        now = now.AddSeconds(1);
        return service.AplicarTextoAsync(studentId, new(text ?? $"{entities.EjercicioTexto}, {entities.CantidadSeries ?? 1} series",
            ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1), entities, null), now, default);
    }

    [Fact]
    public async Task Capture_ExplicitGripUpdate_DoesNotTreatHistoricalUnspecifiedGripAsMatch()
    {
        await ApplyNamed(Entities("Jalón al pecho", count: 4, reps: 12, weight: 20));
        var original = JsonSerializer.Serialize(await Rows());

        var response = await ApplyNamed(Entities("Jalón al pecho") with
        {
            EjercicioNormalizado = PronatedPulldown, Series = [new(1, 10, 100)],
        }, $"{PronatedPulldown}, primera serie de diez repeticiones con cien kilos");

        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
        Assert.True(response.PreserveDraft);
    }

    [Fact]
    public async Task Capture_NewGripBatchWithPendingClarification_DoesNotRenamePreviousGrip()
    {
        await ApplyNamed(Entities(SupinatedPulldown, count: 4, reps: 12, weight: 20)
            with { CampoAclarar = "ejercicio" });
        var original = JsonSerializer.Serialize(await Rows());

        var response = await ApplyNamed(Entities(PronatedPulldown, count: 2, reps: 10, weight: 100));

        Assert.True(response.PreserveDraft);
        Assert.Equal(original, JsonSerializer.Serialize(await Rows()));
        Assert.Equal(0, (await db.AclaracionesPendientes.FindAsync((await Rows())[0].SesionId))!.Reintento);
    }
}
