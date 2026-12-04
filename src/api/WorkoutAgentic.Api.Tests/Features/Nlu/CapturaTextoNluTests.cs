using Microsoft.Extensions.Logging.Abstractions;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Tests.Features.Nlu;

public class CapturaTextoNluTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Analyze_FailedStage_DoesNotReturnSuccessfulClassificationOrPartialEntities(bool classifierFails)
    {
        var stages = new FailedStage(classifierFails);
        var pipeline = new CapturaTextoNlu(stages, stages, NullLogger<CapturaTextoNlu>.Instance);

        var analysis = await pipeline.AnalizarTextoAsync("Jalón cuatro series", default);

        Assert.NotNull(analysis);
        Assert.False(analysis.Clasificacion.Exito);
        Assert.Equal("Fallo de etapa", analysis.Clasificacion.ErrorTitulo);
        Assert.Null(analysis.Entidades);
    }

    private sealed class FailedStage(bool classifierFails) : IIntentClassifier, IEntityExtractor
    {
        public Task<ClasificacionIntent> ClasificarAsync(string texto, CancellationToken cancellationToken) =>
            Task.FromResult(classifierFails ? ClasificacionIntent.Fallo("Fallo de etapa")
                : ClasificacionIntent.Ok(IntentoCaptura.CargaEjercicio, 1));

        public Task<EntidadesExtraidas> ExtraerAsync(string texto, CancellationToken cancellationToken) =>
            Task.FromResult(classifierFails
                ? EntidadesExtraidas.Ok(new("Jalón", null, 4, null, null, null, null, null, null, null))
                : EntidadesExtraidas.Fallo("Fallo de etapa"));
    }
}
