using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal sealed partial class SesionCapturaServicio
{
    private async Task<CapturaRespuesta> ApplyCaptureSequenceAsync(int studentId, AnalisisCaptura first,
        DateTime now, CancellationToken cancellationToken)
    {
        var analyses = new[] { first with { FollowingCaptures = null } }.Concat(first.FollowingCaptures!).ToList();
        var previous = await SesionRecienteAsync(studentId, cancellationToken);
        var previousId = previous?.Id ?? 0;
        if (analyses.Any(analysis => !EsIntentoDeCarga(analysis) || analysis.FollowingCaptures is { Count: > 0 }))
            return new("Separá los ejercicios de los comandos de ayuda o cierre y volvé a enviar; no cambié las filas.", previousId, false, PreserveDraft: true);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var responses = new List<CapturaRespuesta>();
        for (var index = 0; index < analyses.Count; index++)
        {
            // El lote vivo se identifica por fecha: cada bloque recibe un instante
            // distinto para que un dictado posterior sin nombre use solo el último.
            var response = await AplicarTextoAsync(studentId, analyses[index], now.AddTicks(index), cancellationToken);
            if (!response.Accepted || response.AclaracionCreada)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return new(response.MensajeAlumno + " No se aplicó ningún ejercicio de este dictado; corregí el texto y volvé a enviar.",
                    previousId, false, PreserveDraft: true);
            }
            responses.Add(response);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(string.Join(" ", responses.Select(response => response.MensajeAlumno)), responses[^1].SesionId,
            false, PreserveDraft: responses.All(response => response.PreserveDraft), Accepted: true);
    }
}
