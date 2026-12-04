using Microsoft.EntityFrameworkCore;
using WorkoutAgentic.Api.Data;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

internal sealed partial class SesionCapturaServicio
{
    private const string InvalidDetails =
        "No pude asignar los datos con seguridad. Indicá el número de cada serie y sus repeticiones, peso o notas; no cambié las filas.";

    private static SeriesDetail CommonData(EntidadesNlu entities) => new(
        entities.SerieOrdinal ?? 0, entities.Reps, entities.PesoKg, entities.Unidad,
        entities.Comments, entities.Observations, entities.IsOneRepMax);

    private static bool HasData(SeriesDetail detail) => detail.Reps is not null
        || detail.Weight is not null || detail.Unit == Unidad.PesoCorporal
        || !string.IsNullOrWhiteSpace(detail.Comments) || !string.IsNullOrWhiteSpace(detail.Observations)
        || detail.IsOneRepMax is not null;

    private static bool InvalidValues(SeriesDetail detail) => detail.Reps is < 1
        || detail.Weight is < 0
        || (detail.Unit == Unidad.PesoCorporal && detail.Weight is not null)
        || (detail.Unit == Unidad.Tiempo && detail.Weight is not null);

    private static bool IsObservationOnly(SeriesDetail detail) =>
        !string.IsNullOrWhiteSpace(detail.Observations)
        && detail.Reps is null && detail.Weight is null && detail.Unit is null
        && detail.Comments is null && detail.IsOneRepMax is null;

    private static bool IsExerciseObservation(EntidadesNlu entities) =>
        entities.CantidadSeries is null && entities.SerieOrdinal is null
        && entities.Series is not { Count: > 0 }
        && entities.TiempoSegundos is null && entities.DescansoSegundos is null
        && IsObservationOnly(CommonData(entities));

    private static bool IsObservationUpdate(EntidadesNlu entities) =>
        entities.CantidadSeries is null
        && entities.TiempoSegundos is null && entities.DescansoSegundos is null
        && (entities.Series is { Count: > 0 } details
            ? !HasData(CommonData(entities)) && details.All(IsObservationOnly)
            : IsObservationOnly(CommonData(entities)));

    private static string? ValidateCapture(AnalisisCaptura analysis)
    {
        if (!analysis.Clasificacion.Exito) return TextosBot.FalloLectura;
        if (!EsIntentoDeCarga(analysis)) return null;
        if (analysis.Entidades is not { } entities) return TextosBot.FalloLectura;
        var techniqueValidation = ValidateTechniqueCapture(analysis);
        if (techniqueValidation is not null) return techniqueValidation;
        var observationValidation = ValidateObservationRequest(analysis);
        if (observationValidation is not null) return observationValidation;
        if (entities.CampoAclarar is { Length: > 0 } field && field != "ejercicio")
            return entities.PreguntaAclarar ?? InvalidDetails;
        if (entities.CantidadSeries is < 1 or > MaxSeriesLote || entities.SerieOrdinal is < 1)
            return InvalidDetails;
        if (InvalidValues(CommonData(entities))) return InvalidDetails;
        if (entities.CantidadSeries is > 1 && entities.IsOneRepMax is not null)
            return "Indicá en qué serie registraste el RM; no cambié las filas.";
        if (entities.CantidadSeries is { } batchCount)
        {
            for (var index = 1; index <= batchCount; index++)
            {
                var candidate = new RegistroParcial();
                ApplyValues(candidate, CommonData(entities));
                if (entities.Series?.FirstOrDefault(d => d.Ordinal == index) is { } detail)
                    ApplyValues(candidate, detail);
                if (!OneRepMaxRule.IsValid(candidate.IsOneRepMax, candidate.Reps, candidate.PesoKg, candidate.Unidad))
                    return OneRepMaxRule.Clarification;
            }
        }
        if (entities.Series is not { Count: > 0 } details) return null;
        if (details.Count > MaxSeriesLote || details.Select(d => d.Ordinal).Distinct().Count() != details.Count
            || details.Any(d => d.Ordinal < 1 || InvalidValues(d)
                || (entities.CantidadSeries is null && !HasData(d))))
            return InvalidDetails;
        if (entities.CantidadSeries is { } count && details.Any(d => d.Ordinal > count))
            return InvalidDetails;
        // Updates carry values in the details, or in the legacy single-series fields.
        // Mixing both representations without an explicit batch is ambiguous.
        if (entities.CantidadSeries is null && HasData(CommonData(entities))) return InvalidDetails;
        return null;
    }

    private static void ApplyValues(RegistroParcial row, SeriesDetail detail, bool preserveExistingObservations = false)
    {
        if (detail.Reps is { } reps) row.Reps = reps;
        if (detail.Weight is not null || detail.Unit == Unidad.PesoCorporal)
        {
            (row.PesoKg, row.Unidad) = NormalizarValores(detail.Weight, detail.Unit);
        }
        if (!string.IsNullOrWhiteSpace(detail.Comments)) row.Comments = detail.Comments.Trim();
        if (!string.IsNullOrWhiteSpace(detail.Observations)
            && (!preserveExistingObservations || string.IsNullOrWhiteSpace(row.Observations)))
            row.Observations = detail.Observations.Trim();
        if (detail.IsOneRepMax is { } isOneRepMax) row.IsOneRepMax = isOneRepMax;
    }

    private static string BatchMessage(string name, IReadOnlyList<RegistroParcial> rows)
    {
        var message = $"Anotadas {rows.Count} series de {name} ({rows.Min(r => r.NroSerie)} a {rows.Max(r => r.NroSerie)}). Revisá los datos en la cuadrícula.";
        var incomplete = rows.Where(r => !ReglaCompletitudSeries.EstaCompleta(r)).ToList();
        return incomplete.Count == 0 ? message : message + " " + ReglaCompletitudSeries.MensajeParaCompletar(incomplete);
    }

    private async Task<CapturaRespuesta> AplicarDatosSerieAsync(
        SesionCaptura session, AnalisisCaptura analysis, CancellationToken cancellationToken)
    {
        var entities = analysis.Entidades!;
        IReadOnlyList<SeriesDetail> details = entities.Series is { Count: > 0 } multiple
            ? multiple : [CommonData(entities)];
        var all = await db.RegistrosParciales.Include(r => r.Ejercicio)
            .Where(r => r.SesionId == session.Id).ToListAsync(cancellationToken);
        if (all.Count == 0)
            return new(IsObservationUpdate(entities)
                ? "No hay series cargadas en esta sesión. Cargá el ejercicio y sus series antes de agregar observaciones."
                : TextosBot.FueraDeRegla, session.Id, false, PreserveDraft: IsObservationUpdate(entities));

        var name = entities.EjercicioNormalizado ?? entities.EjercicioTexto;
        if (entities.CampoAclarar == "ejercicio" && (name is not null || IsObservationUpdate(entities)))
            return new(TextosBot.PreguntaEjercicioAbierta(entities.PreguntaAclarar), session.Id, false, PreserveDraft: true);

        var observationUpdate = IsObservationUpdate(entities);
        // Preserve ADR-0014: a known ordinal in the live batch may be completed
        // while its exercise name is still being clarified.
        var pendingLiveSeries = observationUpdate && string.IsNullOrWhiteSpace(name)
            && entities.TargetsLastSeries is not true
            && !IsExerciseObservation(entities) && session.AclaracionPendiente?.Campo == "ejercicio";
        List<RegistroParcial> candidates;
        if (string.IsNullOrWhiteSpace(name) && observationUpdate && !pendingLiveSeries)
        {
            // Edits do not change creation order: the last exercise includes all its batches.
            var latest = all.MaxBy(r => r.Id)!;
            name = ExerciseName(latest);
            if (string.IsNullOrWhiteSpace(name) || latest.PendienteAclaracion || latest.DescripcionPendiente)
                return new(ObservationExerciseQuestion, session.Id, false, PreserveDraft: true);
            candidates = all.Where(r => SameExerciseName(ExerciseName(r), name)).ToList();
        }
        else
        {
            candidates = string.IsNullOrWhiteSpace(name)
                ? all.Where(r => r.CreadoUtc == all.Max(f => f.CreadoUtc)).ToList()
                : all.Where(r => MatchesExercise(r, name, entities.EjercicioTexto)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(name) && (ExerciseVariantGuard.HasDifferentGrips(candidates)
            || candidates.Select(ExerciseName).Select(NormalizeExerciseName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1))
            return new(observationUpdate ? ObservationExerciseQuestion : ExerciseVariantGuard.Clarification,
                session.Id, false, PreserveDraft: true);

        if (observationUpdate)
        {
            if (candidates.Count == 0)
                return new($"No encontré el ejercicio {name} en esta sesión. {ObservationExerciseQuestion}", session.Id, false, PreserveDraft: true);
            if (candidates.Select(ExerciseName).Select(NormalizeExerciseName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1
                || (!pendingLiveSeries && candidates.Any(r => r.PendienteAclaracion || r.DescripcionPendiente)))
                return new(ObservationExerciseQuestion, session.Id, false, PreserveDraft: true);
            name = ExerciseName(candidates[0]);
        }

        name ??= candidates.FirstOrDefault()?.EjercicioCanonico
            ?? candidates.FirstOrDefault()?.EjercicioCrudo ?? "el ejercicio";
        if (observationUpdate) return ApplyObservationUpdate(session, entities, candidates, name, analysis.TextoProcesado);
        var targets = new List<(RegistroParcial Row, SeriesDetail Detail)>();
        foreach (var detail in details)
        {
            var matches = candidates.Where(r => r.NroSerie == detail.Ordinal).ToList();
            if (matches.Count == 0)
                return new(TextosBot.SerieSinFila(name, detail.Ordinal), session.Id, false, PreserveDraft: true);
            if (matches.Count != 1)
                return new($"Hay más de una serie {detail.Ordinal} de {name}. Editá la fila correspondiente en la cuadrícula; no cambié los datos.", session.Id, false);
            var candidate = new RegistroParcial
            {
                Reps = matches[0].Reps, PesoKg = matches[0].PesoKg, Unidad = matches[0].Unidad,
                TiempoSeg = matches[0].TiempoSeg, IsOneRepMax = matches[0].IsOneRepMax,
            };
            ApplyValues(candidate, detail);
            if (!OneRepMaxRule.IsValid(candidate.IsOneRepMax, candidate.Reps, candidate.PesoKg, candidate.Unidad, candidate.TiempoSeg))
                return new(OneRepMaxRule.Clarification, session.Id, false);
            targets.Add((matches[0], detail));
        }

        // Validate every destination before changing any row: no partial updates.
        var preservedObservations = targets.Any(t => !string.IsNullOrWhiteSpace(t.Row.Observations)
            && !string.IsNullOrWhiteSpace(t.Detail.Observations));
        foreach (var (row, detail) in targets)
        {
            ApplyValues(row, detail, preserveExistingObservations: true);
            row.PendienteAclaracion = false;
        }
        var message = targets.Count == 1
            ? TextosBot.SerieConDatos(name, targets[0].Row.NroSerie,
                TextosBot.DetalleSerie(targets[0].Row.Reps, targets[0].Row.PesoKg, targets[0].Row.Unidad))
            : $"Actualizadas {targets.Count} series de {name}.";
        if (targets.Any(t => t.Detail.Comments is not null || t.Detail.Observations is not null))
            message += " Notas guardadas en la cuadrícula.";
        if (preservedObservations) message += " Las observaciones que ya estaban cargadas se conservaron.";
        var incomplete = targets.Select(t => t.Row).Where(r => !ReglaCompletitudSeries.EstaCompleta(r)).ToList();
        if (incomplete.Count > 0) message += " " + ReglaCompletitudSeries.MensajeParaCompletar(incomplete);
        return new(message, session.Id, false, Accepted: true);
    }

    private const string ObservationExerciseQuestion =
        "¿De qué ejercicio se trata? Reenviá las observaciones con el nombre del ejercicio y, si corresponden a alguna serie en particular, su número.";

    private static string? ExerciseName(RegistroParcial row) =>
        row.EjercicioCanonico ?? row.Ejercicio?.NombreCanonico ?? row.EjercicioCrudo;

    private static string NormalizeExerciseName(string? name) =>
        string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool SameExerciseName(string? left, string? right) =>
        !string.IsNullOrWhiteSpace(left) && !string.IsNullOrWhiteSpace(right)
        && string.Equals(NormalizeExerciseName(left), NormalizeExerciseName(right), StringComparison.OrdinalIgnoreCase);

    private static bool MatchesExercise(RegistroParcial row, string normalized, string? raw) =>
        ExerciseVariantGuard.MatchesGrip(normalized, row)
        && (SameExerciseName(ExerciseName(row), normalized) || SameExerciseName(row.EjercicioCrudo, normalized)
            || (raw is not null && (SameExerciseName(row.EjercicioCrudo, raw) || SameExerciseName(ExerciseName(row), raw))));
}
