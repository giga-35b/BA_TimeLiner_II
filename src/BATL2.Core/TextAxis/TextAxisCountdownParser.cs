using System.Globalization;
using System.Text.RegularExpressions;

namespace BATL2.Core.TextAxis;

internal static partial class TextAxisCountdownParser
{
    public static bool TryParseLeading(string text, out double seconds, out int length)
    {
        var match = CountdownRegex().Match(text);
        if (!match.Success)
        {
            seconds = 0;
            length = 0;
            return false;
        }

        seconds = ParseMatch(match);
        length = match.Length;
        return true;
    }

    public static TextAxisTrigger CorrectFromSource(TextAxisTrigger trigger, string sourceLine)
    {
        if (trigger.Kind != TextAxisTriggerKind.CountdownTime ||
            trigger.Value is not { } reported ||
            string.IsNullOrWhiteSpace(sourceLine))
        {
            return trigger;
        }

        var candidates = CountdownAnywhereRegex().Matches(sourceLine)
            .Select(ParseMatch)
            .ToArray();
        if (candidates.Length == 0 || candidates.Any(value => NearlyEqual(value, reported)))
        {
            return trigger;
        }

        // Models occasionally interpret 2:56 as 0:56 and 2:55:25 as 0:55.25.
        // Restore the minute component only when the returned value matches the
        // explicit clock's seconds-and-fraction component.
        var corrected = candidates.FirstOrDefault(value =>
            value >= 60 && NearlyEqual(value % 60, reported));
        return corrected >= 60
            ? new TextAxisTrigger(TextAxisTriggerKind.CountdownTime, corrected, trigger.Raw)
            : trigger;
    }

    private static double ParseMatch(Match match)
    {
        var minutes = ParseDouble(match.Groups["min"].Value);
        var seconds = ParseDouble(match.Groups["sec"].Value);
        var fraction = match.Groups["frac"].Value;
        if (!string.IsNullOrWhiteSpace(fraction))
        {
            seconds += ParseDouble("0." + fraction.PadRight(3, '0')[..3]);
        }

        return minutes * 60 + seconds;
    }

    private static double ParseDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;

    private static bool NearlyEqual(double left, double right) => Math.Abs(left - right) < 0.0005;

    [GeneratedRegex(@"^\s*(?<min>\d{1,2}):(?<sec>\d{1,2})(?:(?:\.|:)(?<frac>\d{1,3}))?")]
    private static partial Regex CountdownRegex();

    [GeneratedRegex(@"(?<!\d)(?<min>\d{1,2}):(?<sec>\d{1,2})(?:(?:\.|:)(?<frac>\d{1,3}))?(?!\d)")]
    private static partial Regex CountdownAnywhereRegex();
}
