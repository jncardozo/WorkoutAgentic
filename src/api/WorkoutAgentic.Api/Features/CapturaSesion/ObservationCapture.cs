using System.Text.RegularExpressions;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal sealed partial class SesionCapturaServicio
{
    private static readonly Regex ObservationMarker = new(@"\bobservacion(?:es)?\b", RegexOptions.Compiled);
    private static readonly Regex TrainingDataMarker = new(@"\b(?:series?|repeticiones?|reps|kg|kilos?|kilogramos?)\b", RegexOptions.Compiled);
    private static readonly Regex LastSeriesReference = new(@"\b(?:ultima\s+serie|serie\s+(?:ultima|final))\b", RegexOptions.Compiled);
    // Detecta si también hubo un selector numérico literal, sin convertirlo ni
    // limitar la cantidad de filas del ejercicio. Los valores los extrae el NLU.
    private static readonly Regex ExplicitSeriesReference = new(
        @"\b(?:(?:\d+|primer[oa]?|segund[oa]|tercer[oa]?|cuart[oa]|quint[oa]|sext[oa]|septim[oa]|octav[oa]|noven[oa]|decim[oa]|undecim[oa]|duodecim[oa]|\p{L}+esim[oa])\s+(?:y\s+(?:la\s+)?ultima\s+)?serie|serie\s+(?:numero\s+(?:\d+|\p{L}+)|\d+|uno|una|dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce|trece|catorce|quince|dieciseis|diecisiete|dieciocho|diecinueve|veinti\p{L}+|veinte|treinta|cuarenta|cincuenta|sesenta|setenta|ochenta|noventa|cien|ciento|\p{L}+cientos|mil))\b",
        RegexOptions.Compiled);

    private static Match FirstObservationMarker(string text)
    {
        var explicitMarker = ObservationMarker.Match(text);
        var technique = TrainingTechniques.First(text);
        return !explicitMarker.Success || technique.Success && technique.Index < explicitMarker.Index ? technique : explicitMarker;
    }

    private static bool HasObservationNamePrefix(string source)
    {
        var text = ParseadorAclaraciones.Normalizar(source);
        var marker = FirstObservationMarker(text);
        return marker.Success && marker.Index > 0 && text[..marker.Index].Any(char.IsLetter)
            && !TrainingDataMarker.IsMatch(text[..marker.Index]);
    }

    private static string? ValidateObservationRequest(AnalisisCaptura analysis)
    {
        var entities = analysis.Entidades!;
        var text = ParseadorAclaraciones.Normalizar(analysis.TextoProcesado);
        var marker = FirstObservationMarker(text);
        // Solo nombre opcional + «observaciones»: los números posteriores son
        // relato/selector, no valores para crear o actualizar series.
        var standalone = marker.Success && !TrainingDataMarker.IsMatch(text[..marker.Index])
            && !(entities.CombinedExercises is { Count: > 1 } && !IsObservationUpdate(entities));
        if (standalone && !TrainingTechniques.Contains(marker.Value) && string.IsNullOrWhiteSpace(text[(marker.Index + marker.Length)..]))
            return "¿Qué observación querés guardar? No cambié las filas.";
        if (HasObservationNamePrefix(analysis.TextoProcesado)
            && string.IsNullOrWhiteSpace(entities.EjercicioTexto) && string.IsNullOrWhiteSpace(entities.EjercicioNormalizado))
            return ObservationExerciseQuestion;
        if (standalone && !IsObservationUpdate(entities))
            return entities.PreguntaAclarar ?? "¿Qué observación querés guardar y para qué ejercicio o serie? No cambié las filas.";

        if (entities.TargetsLastSeries is true && !IsObservationUpdate(entities))
            return "La referencia a la última serie debe indicar solo la observación. No cambié las filas.";
        if (entities.TargetsLastSeries is true && entities.Series is { Count: > 1 })
            return "Indicá una sola observación para la última serie. No cambié las filas.";
        if (!IsObservationUpdate(entities)) return null;

        var saysLast = LastSeriesReference.IsMatch(text);
        if (saysLast != (entities.TargetsLastSeries is true))
            return "No pude identificar con seguridad la referencia a la última serie. Reenviá la observación con el ejercicio y la serie; no cambié las filas.";
        return null;
    }

    private static CapturaRespuesta ApplyObservationUpdate(SesionCaptura session, EntidadesNlu entities,
        List<RegistroParcial> candidates, string name, string source)
    {
        var targets = new List<(RegistroParcial Row, string Note)>();
        if (entities.TargetsLastSeries is true)
        {
            var ordinal = candidates.Max(row => row.NroSerie);
            var details = entities.Series;
            var explicitSelector = ExplicitSeriesReference.IsMatch(ParseadorAclaraciones.Normalizar(source));
            // Un proveedor puede numerar como «1» un detalle relativo a «última».
            // Ese índice no es un ordinal dicho por el alumno: usar el máximo real.
            if (explicitSelector && (entities.SerieOrdinal is null && details is not { Count: > 0 }
                || entities.SerieOrdinal is { } explicitOrdinal && explicitOrdinal != ordinal
                || details?.Any(detail => detail.Ordinal != ordinal) == true))
                return new($"La última serie de {name} es la {ordinal}. Aclará a qué serie corresponde la observación; no cambié las filas.",
                    session.Id, false, PreserveDraft: true);
            var last = candidates.Where(row => row.NroSerie == ordinal).ToList();
            if (last.Count != 1) return AmbiguousObservationOrdinal(session.Id, name, ordinal);
            targets.Add((last[0], entities.Observations ?? details!.Single().Observations!));
        }
        else if (entities.SerieOrdinal is not null || entities.Series is { Count: > 0 })
        {
            var details = entities.Series is { Count: > 0 } series ? series : [CommonData(entities)];
            foreach (var detail in details)
            {
                var matches = candidates.Where(row => row.NroSerie == detail.Ordinal).ToList();
                if (matches.Count == 0)
                    return new(TextosBot.SerieSinFila(name, detail.Ordinal), session.Id, false, PreserveDraft: true);
                if (matches.Count != 1) return AmbiguousObservationOrdinal(session.Id, name, detail.Ordinal);
                targets.Add((matches[0], detail.Observations!));
            }
        }
        else
        {
            targets.AddRange(candidates.Select(row => (row, entities.Observations!)));
        }

        // Resolver y validar todos los destinos antes de llenar solo campos vacíos.
        var empty = targets.Where(target => string.IsNullOrWhiteSpace(target.Row.Observations)).ToList();
        foreach (var (row, note) in empty) row.Observations = note.Trim();
        var preserved = targets.Count - empty.Count;
        var message = empty.Count switch
        {
            0 => $"Las series indicadas de {name} ya tienen observaciones. Conservé las existentes; podés revisarlas en la cuadrícula.",
            1 => $"Observación guardada en la serie {empty[0].Row.NroSerie} de {name}. Revisala en la cuadrícula.",
            _ => $"Observaciones guardadas en las {empty.Count} series de {name}. Revisalas en la cuadrícula.",
        };
        if (empty.Count > 0 && preserved > 0)
            message += $" Conservé las observaciones existentes de {preserved} {(preserved == 1 ? "serie" : "series")}.";
        return new(message, session.Id, false, PreserveDraft: empty.Count == 0, Accepted: true);
    }

    private static CapturaRespuesta AmbiguousObservationOrdinal(int sessionId, string name, int ordinal) =>
        new($"Hay más de una serie {ordinal} de {name}. Editá la fila correspondiente en la cuadrícula; no cambié los datos.",
            sessionId, false, PreserveDraft: true);
}
