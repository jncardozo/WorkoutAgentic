using System.Text.RegularExpressions;
using WorkoutAgentic.Api.Data.Entities;
using WorkoutAgentic.Api.Features.Nlu;

namespace WorkoutAgentic.Api.Features.CapturaSesion;

// Protege calificadores explícitos de identidad, sin catálogo ni similitud de nombres.
// El modelo puede normalizar sinónimos, pero no borrar/cambiar un agarre declarado.
internal static class ExerciseVariantGuard
{
    internal const string Clarification =
        "¿Cuál es el nombre completo del ejercicio y qué agarre utilizaste? No cambié las filas; corregí el dictado y volvé a enviarlo.";

    private static readonly Regex GripWords = new(
        @"\b(?:pron[oa]s?|supin[oa]s?|neutr[oa]s?|pronacion|supinacion)\b", RegexOptions.Compiled);
    private static readonly Regex DataStart = new(
        @"\b(?:series?|repeticiones?|reps|observacion(?:es)?|comentarios?)\b", RegexOptions.Compiled);
    private static readonly Regex Separators = new(@"[^\p{L}\p{N}]+", RegexOptions.Compiled);

    internal static (EntidadesNlu Entities, string? Question) Protect(
        EntidadesNlu entities, string source, bool inspectPrefix)
    {
        var raw = Grips(entities.EjercicioTexto);
        var normalized = Grips(entities.EjercicioNormalizado ?? entities.EjercicioTexto);
        var prefix = Normalize(source);
        var data = DataStart.Match(prefix);
        if (data.Success) prefix = prefix[..data.Index];
        var declared = inspectPrefix ? Grips(prefix) : [];

        if (raw.Count > 1 || normalized.Count > 1 || declared.Count > 1
            || (declared.Count == 1 && raw.Count == 1 && !declared.SetEquals(raw)))
            return (entities, Clarification);

        var expected = declared.Count == 1 ? declared : raw;
        if (expected.SetEquals(normalized)) return (entities, null);

        // Solo el nombre literal, comprobable en el texto recibido, puede rescatar
        // una normalización que perdió/cambió el agarre. No reconstruir variantes.
        var literal = Normalize(entities.EjercicioTexto);
        if (expected.Count == 1 && expected.SetEquals(raw) && literal.Length > 0
            && $" {Normalize(source)} ".Contains($" {literal} ", StringComparison.Ordinal))
            return (entities with { EjercicioNormalizado = entities.EjercicioTexto!.Trim() }, null);

        return (entities, Clarification);
    }

    internal static bool MatchesGrip(string requested, RegistroParcial row)
    {
        var expected = Grips(requested);
        var actual = Grips(row.EjercicioCanonico ?? row.Ejercicio?.NombreCanonico);
        actual.UnionWith(Grips(row.EjercicioCrudo));
        return actual.Count <= 1 && (expected.Count == 0 || expected.SetEquals(actual));
    }

    internal static bool HasDifferentGrips(IEnumerable<RegistroParcial> rows) =>
        rows.SelectMany(row => Grips(row.EjercicioCanonico ?? row.Ejercicio?.NombreCanonico)
            .Concat(Grips(row.EjercicioCrudo))).Distinct(StringComparer.Ordinal).Take(2).Count() > 1;

    internal static bool ConflictsWithDeclaredGrip(string requested, RegistroParcial row)
    {
        var expected = Grips(requested);
        var actual = Grips(row.EjercicioCanonico ?? row.Ejercicio?.NombreCanonico);
        actual.UnionWith(Grips(row.EjercicioCrudo));
        return expected.Count > 0 && actual.Count > 0 && !expected.SetEquals(actual);
    }

    private static HashSet<string> Grips(string? name) => GripWords.Matches(Normalize(name))
        .Select(match => match.Value.StartsWith("pron", StringComparison.Ordinal) ? "prono"
            : match.Value.StartsWith("supin", StringComparison.Ordinal) ? "supino" : "neutro")
        .ToHashSet(StringComparer.Ordinal);

    private static string Normalize(string? text) =>
        Separators.Replace(ParseadorAclaraciones.Normalizar(text), " ").Trim();
}
