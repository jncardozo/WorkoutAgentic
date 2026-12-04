using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using WorkoutAgentic.Api.Features.CapturaTexto;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.CapturaTexto;

public partial class CapturaTextoEndpointTests
{
    private const string TechniqueFirst = "Press de banca una serie 12 repeticiones con 40 kg drop set 8 con 10. ";
    private const string TechniqueNext = "Remo dos series 10 con 60";

    private static AnalisisCaptura TechniqueAnalysis(string source) => new(source, Clasif(IntentoCaptura.CargaEjercicio),
        new("Press de banca", null, 1, 12, 40, null, null, null, null, null,
            "Press de banca", Observations: "Drop set 8 con 10"), null, FollowingExerciseText: TechniqueNext);

    [Fact]
    public async Task Capture_TechniqueThenIndependentExercise_InterpretsEachAndKeepsNotesSeparated()
    {
        var text = TechniqueFirst + TechniqueNext;
        _nlu.Guion(text, TechniqueAnalysis(text));
        _nlu.Guion(TechniqueNext, AnalisisAlta(0, "Remo", TechniqueNext, 2) with
        {
            Entidades = new("Remo", null, 2, 10, 60, null, null, null, null, null, "Remo"),
            ResolucionEjercicio = null,
        });
        var response = await (await Client()).PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });

        response.EnsureSuccessStatusCode();
        var body = Deserialize(await response.Content.ReadAsStringAsync());
        var rows = body.Respuesta.Sesion!.Filas;
        Assert.False(body.PreserveDraft);
        Assert.Equal(2, _nlu.Consultas);
        Assert.Equal(new[] { "Press de banca", "Remo", "Remo" }, rows.Select(row => row.EjercicioCanonico));
        Assert.Equal(new[] { "Drop set 8 con 10", null, null }, rows.Select(row => row.Observations));
        Assert.Equal(new int?[] { 12, 10, 10 }, rows.Select(row => row.Reps));
        Assert.Equal(new decimal?[] { 40, 60, 60 }, rows.Select(row => row.PesoKg));
        Assert.Equal(2, await ConDbAsync(db => Task.FromResult(db.CaptureUsage.Single(usage => usage.Scope == "student:1").Requests)));
    }

    [Fact]
    public async Task Capture_FailedContinuation_LeavesFirstExerciseUnapplied()
    {
        var text = TechniqueFirst + TechniqueNext;
        _nlu.Guion(text, TechniqueAnalysis(text));
        _nlu.Guion(TechniqueNext, null);

        var response = await (await Client()).PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(2, _nlu.Consultas);
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Theory]
    [InlineData("Remo dos series 10 con 65")]
    [InlineData("Press de banca una serie 12 repeticiones con 40 kg drop set 8 con 10. Remo dos series 10 con 60")]
    [InlineData("Remo dos series")]
    public async Task Capture_NonLiteralOrNonShrinkingContinuation_IsRejected(string invalidSuffix)
    {
        var text = TechniqueFirst + TechniqueNext;
        _nlu.Guion(text, TechniqueAnalysis(text) with { FollowingExerciseText = invalidSuffix });

        var response = await (await Client()).PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, _nlu.Consultas);
        Assert.Equal(0, await SesionesEnDbAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Capture_ContinuationBudgetOrExerciseLimit_StopsBeforeAnyApplication(bool quotaLimit)
    {
        var text = TechniqueFirst + TechniqueNext;
        _nlu.Guion(text, TechniqueAnalysis(text));
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.PostConfigure<CaptureLimitsOptions>(options =>
            {
                if (quotaLimit) options.DailyRequestsPerStudent = 1;
                else options.MaxExercisesPerMessage = 1;
            })));
        using var client = await AuthTestClient.ForSeededStudent(factory);

        var response = await client.PostAsJsonAsync("/api/capturas/1/texto", new { texto = text });

        Assert.Equal(quotaLimit ? HttpStatusCode.TooManyRequests : HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, _nlu.Consultas);
        Assert.Equal(0, await SesionesEnDbAsync());
    }
}
