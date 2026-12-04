using System.Text.RegularExpressions;

namespace WorkoutAgentic.Api.Features.Nlu;

internal static class TrainingTechniques
{
    private static readonly Regex Terms = new(
        @"\b(?:super[\s-]*series?|supersets?|drop[\s-]*sets?|descargas?|series?\s+descendentes?|rest[\s-]*pauses?|biseries?|triseries?|series?\s+gigantes?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Match First(string text) => Terms.Match(text);
    internal static bool Contains(string? text) => text is not null && Terms.IsMatch(text);
}
