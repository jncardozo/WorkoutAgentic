using System.Globalization;
using System.Text.RegularExpressions;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal sealed partial class SesionCapturaServicio
{
    private const string TechniqueQuestion =
        "No pude separar con seguridad la serie principal del detalle de la técnica. Indicá el ejercicio, su serie y los datos principales, seguidos de la técnica; no cambié las filas.";
    private static readonly Regex TechniqueReps = new(@"\b(?<value>\d+)\s*(?:repeticion(?:es)?|reps)\b", RegexOptions.Compiled);
    private static readonly Regex TechniqueWeight = new(@"\b(?<value>\d+(?:[.,]\d+)?)\s*(?:kg|kilos?|kilogramos?)\b", RegexOptions.Compiled);
    private static readonly Regex TechniqueSeparators = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);

    private static string? ValidateTechniqueCapture(AnalisisCaptura analysis)
    {
        var marker = TrainingTechniques.First(analysis.TextoProcesado);
        if (!marker.Success) return null;
        var entities = analysis.Entidades!;
        if (entities.CampoAclarar is not null) return entities.PreguntaAclarar ?? TechniqueQuestion;
        if (!TrainingTechniques.Contains(entities.Observations)
            && entities.Series?.Any(detail => TrainingTechniques.Contains(detail.Observations)) != true)
            return TechniqueQuestion;

        var prefix = analysis.TextoProcesado[..marker.Index];
        var combination = entities.CombinedExercises is { Count: > 1 };
        var literal = TechniqueNameKey(entities.EjercicioTexto ?? entities.EjercicioNormalizado);
        if (!combination && literal.Length > 0 && marker.Index > 0
            && !$" {TechniqueNameKey(prefix)} ".Contains($" {literal} ", StringComparison.Ordinal))
            return TechniqueQuestion;

        var notes = new[] { entities.Observations }
            .Concat(entities.Series?.Select(detail => detail.Observations) ?? []);
        // Los selectores se extraen del relato. Si una nueva cláusula de serie
        // quedó dentro de la nota, no aceptar que se pierdan sus datos normales.
        if (notes.Any(note => note is not null
            && ExplicitSeriesReference.IsMatch(ParseadorAclaraciones.Normalizar(note))))
            return TechniqueQuestion;

        // Una serie principal con cifras inequívocas antes de la técnica no puede
        // recibir por error las cifras del drop set. No deducir cifras ausentes.
        if (!combination && !IsObservationUpdate(entities) && (entities.CantidadSeries == 1
            || entities.CantidadSeries is null && entities.SerieOrdinal is not null && entities.Series is not { Count: > 0 }))
        {
            var detail = entities.Series?.FirstOrDefault(d => d.Ordinal == 1);
            var reps = detail?.Reps ?? entities.Reps;
            var weight = detail?.Weight ?? entities.PesoKg;
            var unit = detail?.Unit ?? entities.Unidad;
            var normalized = ParseadorAclaraciones.Normalizar(prefix);
            var explicitReps = TechniqueValues(TechniqueReps, normalized);
            var explicitWeights = TechniqueValues(TechniqueWeight, normalized);
            if (explicitReps.Count == 1 && reps is { } count && explicitReps[0] != count
                || explicitWeights.Count == 1 && weight is { } kg && (explicitWeights[0] != kg || unit is Unidad.Lb or Unidad.PesoCorporal))
                return TechniqueQuestion;
        }
        return null;
    }

    private static List<decimal> TechniqueValues(Regex expression, string text) => expression.Matches(text)
        .Select(match => decimal.TryParse(match.Groups["value"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? (decimal?)value : null)
        .Where(value => value.HasValue).Select(value => value!.Value).Distinct().ToList();

    private static string TechniqueNameKey(string? text) =>
        TechniqueSeparators.Replace(ParseadorAclaraciones.Normalizar(text), " ").Trim();
}
