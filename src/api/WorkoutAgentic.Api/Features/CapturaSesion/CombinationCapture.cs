using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal sealed partial class SesionCapturaServicio
{
    private const string CombinationQuestion =
        "No pude separar los ejercicios de la combinación con seguridad. Indicá sus nombres y los datos de cada serie; conservé tu dictado y no cambié las filas.";
    private const string EnumeratedSeriesQuestion =
        "Indicá las series desde la primera, sin saltos ni números repetidos, o aclarame cuáles querés actualizar. No cambié las filas.";
    private const string IncompleteTrisetNotice =
        "Dictaste triserie pero mencionaste dos ejercicios, así que te cargué dos ejercicios. El principal está en la planilla y el complemento en Observaciones.";
    private static readonly Regex ExplicitSeriesUpdate = new(
        @"^\s*(?:(?:por favor|quiero|necesito)\s+)?(?:actualiz[ae]\p{L}*|correg[ií]\p{L}*|corrig\p{L}*|modific\p{L}*|cambi[ae]\p{L}*)\b", RegexOptions.Compiled);
    private static readonly Regex[] CombinationModifiers =
    [
        new(@"\bbarras?\b", RegexOptions.Compiled), new(@"\bmancuernas?\b", RegexOptions.Compiled),
        new(@"\bpoleas?\b", RegexOptions.Compiled), new(@"\bmaquinas?\b", RegexOptions.Compiled),
        new(@"\binclinad[oa]s?\b", RegexOptions.Compiled), new(@"\bdeclinad[oa]s?\b", RegexOptions.Compiled),
        new(@"\bplan[oa]s?\b", RegexOptions.Compiled), new(@"\bunilateral(?:es)?\b", RegexOptions.Compiled),
        new(@"\bbilateral(?:es)?\b", RegexOptions.Compiled),
    ];

    private static EntidadesNlu PreserveCombinationModifiers(EntidadesNlu entities)
    {
        if (entities.CombinedExercises is not { Count: > 1 }) return entities;
        var raw = TechniqueNameKey(entities.EjercicioTexto);
        var normalized = TechniqueNameKey(entities.EjercicioNormalizado ?? entities.EjercicioTexto);
        return CombinationModifiers.Any(modifier => modifier.IsMatch(raw) != modifier.IsMatch(normalized))
            ? entities with { EjercicioNormalizado = entities.EjercicioTexto!.Trim() }
            : entities;
    }

    private static string? ValidateCombinationCapture(AnalisisCaptura analysis)
    {
        if (!EsIntentoDeCarga(analysis) || analysis.Entidades is not { } entities) return null;
        var members = entities.CombinedExercises;
        if (members is null) return null;
        var size = TrainingTechniques.CombinationSize(analysis.TextoProcesado);
        if (size is null || members.Count < 2 || members.Count > size
            || members.Any(member => member is null || string.IsNullOrWhiteSpace(member.Exercise) || member.ExternalLoad is null)
            || members.Select(member => TechniqueNameKey(member.Exercise)).Distinct().Count() != members.Count)
            return CombinationQuestion;

        // Lista literal y en orden: no aceptar miembros inventados ni ordenar
        // un complemento por semejanza. La categoría la interpreta el NLU.
        var source = $" {TechniqueNameKey(analysis.TextoProcesado)} ";
        var previousPosition = -1;
        foreach (var member in members)
        {
            var position = source.IndexOf($" {TechniqueNameKey(member.Exercise)} ", StringComparison.Ordinal);
            if (position < 0 || position <= previousPosition) return CombinationQuestion;
            previousPosition = position;
        }
        var principal = members.FirstOrDefault(member => member.ExternalLoad is true) ?? members[0];
        if (TechniqueNameKey(entities.EjercicioTexto) != TechniqueNameKey(principal.Exercise))
            return CombinationQuestion;
        var values = new[] { CommonData(entities) }.Concat(entities.Series ?? []);
        if (principal.ExternalLoad is true && values.Any(value => value.Unit == Unidad.PesoCorporal)
            || principal.ExternalLoad is false && values.Any(value => value.Weight is not null || value.Unit is not (null or Unidad.PesoCorporal)))
            return CombinationQuestion;
        if (!IsObservationUpdate(entities))
        {
            var notes = entities.CantidadSeries is >= 1 and <= MaxSeriesLote
                ? Enumerable.Range(1, entities.CantidadSeries.Value).Select(ordinal =>
                    entities.Series?.FirstOrDefault(detail => detail.Ordinal == ordinal)?.Observations ?? entities.Observations)
                : entities.Series is { Count: > 0 } details
                    ? details.Select(detail => detail.Observations ?? entities.Observations)
                    : [entities.Observations];
            foreach (var note in notes)
            {
                if (note is null || !TrainingTechniques.Contains(note)) return CombinationQuestion;
                var text = $" {TechniqueNameKey(note)} ";
                if (members.Where(member => member != principal).Any(member =>
                    !text.Contains($" {TechniqueNameKey(member.Exercise)} ", StringComparison.Ordinal)))
                    return CombinationQuestion;
            }
        }
        return null;
    }

    private static string? ValidateSeriesEnumeration(AnalisisCaptura analysis)
    {
        if (!EsIntentoDeCarga(analysis) || analysis.Entidades is not { SeriesFromOrdinals: true } entities) return null;
        var details = entities.Series;
        if (entities.CantidadSeries is not null || entities.SerieOrdinal is not null
            || string.IsNullOrWhiteSpace(entities.EjercicioTexto) || IsObservationUpdate(entities)
            || HasData(CommonData(entities) with { Unit = null }) || details is not { Count: > 0 and <= MaxSeriesLote }
            || !details.Select(detail => detail.Ordinal).Order().SequenceEqual(Enumerable.Range(1, details.Count))
            || !ExplicitSeriesReference.IsMatch(ParseadorAclaraciones.Normalizar(analysis.TextoProcesado))
            || ExplicitSeriesUpdate.IsMatch(ParseadorAclaraciones.Normalizar(analysis.TextoProcesado)))
            return EnumeratedSeriesQuestion;
        return null;
    }

    private async Task<AnalisisCaptura> PrepareCombinationAndEnumerationAsync(int studentId,
        AnalisisCaptura analysis, CancellationToken cancellationToken)
    {
        if (!EsIntentoDeCarga(analysis) || analysis.Entidades is not { } entities) return analysis;
        if (entities.SeriesFromOrdinals is true)
        {
            entities = entities with
            {
                Series = entities.Series!.Select(detail => detail with { Unit = detail.Unit ?? entities.Unidad }).ToArray(),
                Unidad = null,
            };
            var current = await SesionRecienteAsync(studentId, cancellationToken);
            var rows = current is null ? [] : await db.RegistrosParciales.Include(row => row.Ejercicio)
                .Where(row => row.SesionId == current.Id).ToListAsync(cancellationToken);
            var name = entities.EjercicioNormalizado ?? entities.EjercicioTexto!;
            var exists = rows.Any(row => MatchesExercise(row, name, entities.EjercicioTexto));
            // Una enumeración de un ejercicio ya cargado actualiza sus ordinales;
            // no agrega otro lote ni cambia sus números. Solo el nuevo crea filas.
            entities = entities with
            {
                CantidadSeries = exists ? null : entities.Series!.Count,
                SeriesFromOrdinals = null,
            };
        }
        if (entities.CombinedExercises is { Count: > 1 } members
            && members.All(member => member.ExternalLoad is false) && !IsObservationUpdate(entities))
        {
            entities = entities.CantidadSeries is null && entities.Series is { Count: > 0 } details
                ? entities with { Series = details.Select(detail => detail with { Unit = Unidad.PesoCorporal }).ToArray() }
                : entities with { Unidad = Unidad.PesoCorporal };
        }
        return analysis with { Entidades = entities };
    }

    private static CapturaRespuesta AddCombinationNotice(CapturaRespuesta response, AnalisisCaptura analysis) =>
        response.Accepted && !response.PreserveDraft && !response.AclaracionCreada
        && analysis.Entidades?.CombinedExercises is { Count: 2 }
        && TrainingTechniques.CombinationSize(analysis.TextoProcesado) == 3
            ? response with { MensajeAlumno = response.MensajeAlumno + " " + IncompleteTrisetNotice }
            : response;
}
