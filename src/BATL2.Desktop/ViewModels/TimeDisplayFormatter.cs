using System;
using System.Globalization;
using System.Linq;

namespace BATL2.Desktop.ViewModels;

public static class TimeDisplayFormatter
{
    public static string Format(double seconds)
    {
        var value = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        value = Math.Round(value * 30, MidpointRounding.AwayFromZero) / 30d;
        var minutes = (int)Math.Floor(value / 60d);
        var remainder = value - minutes * 60d;
        if (remainder >= 59.9995)
        {
            minutes++;
            remainder = 0;
        }

        return $"{minutes}:{remainder.ToString("00.0##", CultureInfo.InvariantCulture)}";
    }

    public static string FormatSigned(double seconds)
    {
        var value = double.IsFinite(seconds) ? seconds : 0;
        var rounded = Math.Round(value * 30, MidpointRounding.AwayFromZero) / 30d;
        return rounded < 0 ? $"-{Format(-rounded)}" : Format(rounded);
    }

    public static string FormatMilliseconds(double seconds)
    {
        var value = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        value = Math.Round(value, 3, MidpointRounding.AwayFromZero);
        var minutes = (int)Math.Floor(value / 60d);
        var remainder = value - minutes * 60d;
        if (remainder >= 59.9995)
        {
            minutes++;
            remainder = 0;
        }

        return $"{minutes}:{remainder.ToString("00.000", CultureInfo.InvariantCulture)}";
    }

    public static string FormatSeconds(double seconds)
    {
        var value = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        value = Math.Round(value * 30, MidpointRounding.AwayFromZero) / 30d;
        return value.ToString("0.0##", CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split(':');
        if (parts.Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
            !double.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var remainder) ||
            minutes < 0 || remainder < 0 || remainder >= 60)
        {
            return false;
        }

        seconds = minutes * 60d + remainder;
        return true;
    }

    public static bool TryParseUserInput(string? text, out double seconds)
    {
        seconds = 0;
        var normalized = text?.Trim().Replace('：', ':');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        if (!normalized.Contains(':'))
        {
            return double.TryParse(
                normalized,
                NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out seconds) && seconds >= 0;
        }

        return TryParse(normalized, out seconds);
    }

    public static bool TryParseSecondsInput(string? text, out double seconds)
    {
        seconds = 0;
        var normalized = text?.Trim();
        return !string.IsNullOrWhiteSpace(normalized) &&
               !normalized.Contains(':') &&
               !normalized.Contains('：') &&
               double.TryParse(
                   normalized,
                   NumberStyles.AllowDecimalPoint,
                   CultureInfo.InvariantCulture,
                   out seconds) &&
               seconds >= 0;
    }

    public static bool TryParseSignedUserInput(string? text, out double seconds)
    {
        seconds = 0;
        var normalized = text?.Trim().Replace('：', ':');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var isNegative = normalized.StartsWith("-", StringComparison.Ordinal);
        var unsigned = isNegative ? normalized[1..] : normalized;
        if (!TryParseUserInput(unsigned, out var magnitude))
        {
            return false;
        }

        seconds = isNegative ? -magnitude : magnitude;
        return true;
    }

    public static bool IsEditableText(string? text)
    {
        if (text is null)
        {
            return false;
        }

        if (text.Count(character => character is ':' or '：') > 1 || text.Count(character => character == '.') > 1)
        {
            return false;
        }

        foreach (var character in text)
        {
            if (!char.IsDigit(character) && character is not ':' and not '：' and not '.')
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsSecondsEditableText(string? text)
    {
        if (text is null || text.Count(character => character == '.') > 1)
        {
            return false;
        }

        return text.All(character => char.IsDigit(character) || character == '.');
    }

    public static bool IsSignedEditableText(string? text)
    {
        if (text is null)
        {
            return false;
        }

        return text == "-" ||
               (text.StartsWith("-", StringComparison.Ordinal)
                   ? IsEditableText(text[1..])
                   : IsEditableText(text));
    }
}
