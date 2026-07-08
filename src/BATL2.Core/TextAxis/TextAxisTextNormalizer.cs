using System.Text;
using System.Text.RegularExpressions;

namespace BATL2.Core.TextAxis;

public static class TextAxisTextNormalizer
{
    public static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Replace("\r\n", "\n").Replace('\r', '\n'))
        {
            builder.Append(ch switch
            {
                '：' => ':',
                '（' => '(',
                '）' => ')',
                '［' => '[',
                '］' => ']',
                '【' => '[',
                '】' => ']',
                '，' => ',',
                '、' => ',',
                '；' => ';',
                '。' => '.',
                '＊' => '*',
                '×' => '*',
                '＋' => '+',
                '－' => '-',
                '—' => '-',
                '―' => '-',
                '　' => ' ',
                _ => ch
            });
        }

        return Regex.Replace(
            builder.ToString(),
            @"(?im)(^|[\s,;+\-])auto\s*",
            "$1最速");
    }

    public static string SimplifyName(string text)
    {
        var normalized = Normalize(text).Trim().ToLowerInvariant();
        var builder = new StringBuilder(normalized.Length);
        var depth = 0;
        foreach (var ch in normalized)
        {
            if (ch is '(' or '[')
            {
                depth++;
                continue;
            }

            if (ch is ')' or ']')
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth == 0 && !char.IsWhiteSpace(ch) && ch is not '-' and not '_' and not '·')
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }
}
