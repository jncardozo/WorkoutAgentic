using System.Text.RegularExpressions;

namespace WorkoutAgentic.Api.Features.Nlu;

internal static class TrainingTechniques
{
    private static readonly Regex Terms = new(
        @"\b(?:s[uú]per[\s-]*series?|supersets?|drop[\s-]*sets?|descargas?|series?\s+descendentes?|rest[\s-]*pauses?|biseries?|tri[\s-]*series?|series?\s+gigantes?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static Match First(string text) => Terms.Match(text);
    internal static bool Contains(string? text) => text is not null && Terms.IsMatch(text);

    private static readonly Regex Combinations = new(
        @"\b(?:s[uú]per[\s-]*series?|supersets?|biseries?|tri[\s-]*series?)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static int? CombinationSize(string text)
    {
        var marker = Combinations.Match(text);
        return !marker.Success ? null : marker.Value.StartsWith("tri", StringComparison.OrdinalIgnoreCase) ? 3 : 2;
    }
}
