using System.Globalization;
using System.Text;

namespace AmiIptvParser;

/// <summary>
/// Detector of adult-content groups. The word list lives in a single
/// place so it can grow. Comparison removes accents and case and
/// matches whole tokens, so "SEXTO" does not match "sexo" while
/// "CINE PELÍCULAS XXX" does match "xxx".
/// </summary>
public static class AdultContentFilter
{
    /// <summary>Words that mark a group as adult content, already normalized (lowercase, no accents).</summary>
    public static IReadOnlyList<string> Words { get; } = Array.AsReadOnly<string>(
    [
        "xxx",
        "adulto",
        "adultos",
        "porno",
        "erotico",
        "sexo",
        "sexual",
        "pornografico",
        "pornografica",
    ]);

    /// <summary>Whether a group name marks adult content.</summary>
    /// <param name="groupName">Group name to check. Null or blank is not adult.</param>
    /// <returns>True when any token of the name is an adult word or contains "xxx".</returns>
    public static bool IsAdultGroup(string? groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName))
        {
            return false;
        }

        string normalized = RemoveDiacritics(groupName.ToLowerInvariant());
        return Tokenize(normalized).Any(static token =>
            Words.Contains(token, StringComparer.Ordinal) || token.Contains("xxx", StringComparison.Ordinal));
    }

    private static IEnumerable<string> Tokenize(string value)
    {
        int start = -1;
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsLetterOrDigit(value[i]))
            {
                if (start < 0)
                {
                    start = i;
                }
            }
            else if (start >= 0)
            {
                yield return value[start..i];
                start = -1;
            }
        }

        if (start >= 0)
        {
            yield return value[start..];
        }
    }

    private static string RemoveDiacritics(string value)
    {
        string decomposed = value.Normalize(NormalizationForm.FormD);
        return string.Concat(decomposed.Where(static c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }
}
