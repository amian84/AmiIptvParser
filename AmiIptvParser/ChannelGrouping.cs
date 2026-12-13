using System.Globalization;
using System.Text;

namespace AmiIptvParser;

/// <summary>
/// Grouping key for repeated channels: variants of the same channel
/// ("La 1 HD 1080", "La 1 HD", "M+ HD", "M+ SD") share a key and can be
/// shown as a single item. The base name of the title rules; the
/// <c>tvg-id</c> is only used when the title leaves no base name (for
/// example a title of "HD ES"). The <c>tvg-id</c> is empty in most real
/// playlists and is sometimes wrong or different per variant ("M+ HD"
/// versus "M+ SD"), so it cannot rule over the title: two variants with
/// the same base name and different tvg-ids are the same channel. Both
/// are normalized the same way (accents, case, quality, country,
/// variant). The content kind is part of the key so a channel never
/// merges with a movie of the same name, and so is the group
/// (<c>group-title</c>): without it, the same channel repeated in
/// different groups (for example "AXN HD" in a national group and in a
/// regional one) merged into a single item with many indistinguishable
/// variants, and picking one could play a stream from another group.
/// With the group in the key, each group has its own item and its
/// variant picker only offers variants from that group.
/// </summary>
public static class ChannelGrouping
{
    private static readonly string[] QualityTokens = ["hd", "fhd", "uhd", "4k", "1080", "720", "sd", "hevc"];

    // Base names too generic to group by: "TV HD" and "TV SD" from
    // different channels must not merge just because removing the
    // quality leaves "tv". With these names (and with a single loose
    // letter, for example "M HD") the full normalized title is used,
    // quality included, so only truly identical titles group. "M+"
    // does not fall here: the "+" is kept in the base name ("m+") and
    // tells it apart from a bare "M", and its quality variants still
    // group together.
    private static readonly string[] GenericBaseNames = ["tv", "canal", "channel", "live", "directo"];

    /// <summary>Grouping key of an entry. Entries with the same key are variants of one item.</summary>
    /// <param name="entry">Entry to key.</param>
    /// <returns>The key, in the form <c>Kind:group:base-name</c>.</returns>
    public static string GroupKey(PlaylistEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        string baseName = BaseName(entry.Title);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = BaseName(entry.TvgId);
        }

        if (string.IsNullOrWhiteSpace(baseName) || IsTooGeneric(baseName))
        {
            baseName = NormalizeFallback(string.IsNullOrWhiteSpace(entry.Title) ? entry.TvgId : entry.Title);
        }

        return entry.Kind + ":" + NormalizeGroup(entry.Group) + ":" + baseName;
    }

    /// <summary>
    /// Labels for a variant picker, one per variant and in the same
    /// order. Pickers usually return the chosen label as text, so the
    /// labels must be unique: showing the title as-is made repeated
    /// titles ("AXN HD", "AXN HD") always resolve to the first variant
    /// with that title, whichever one was tapped. When a title repeats,
    /// the group is appended in parentheses, and when it still repeats
    /// (same title and same group) every repetition is numbered
    /// ("AXN HD (Spain) (1)", "AXN HD (Spain) (2)") so each picker entry
    /// is distinguishable and selectable.
    /// </summary>
    /// <param name="variants">Variants of one item, in display order.</param>
    /// <returns>One unique label per variant.</returns>
    public static IReadOnlyList<string> VariantLabels(IReadOnlyList<PlaylistEntry> variants)
    {
        ArgumentNullException.ThrowIfNull(variants);
        var titleCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (PlaylistEntry variant in variants)
        {
            string title = DisplayTitle(variant);
            titleCounts[title] = titleCounts.GetValueOrDefault(title) + 1;
        }

        var labels = new List<string>(variants.Count);
        foreach (PlaylistEntry variant in variants)
        {
            string title = DisplayTitle(variant);
            string label = title;
            if (titleCounts[title] > 1 && !string.IsNullOrWhiteSpace(variant.Group))
            {
                label = title + " (" + variant.Group.Trim() + ")";
            }

            labels.Add(label);
        }

        var labelCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string label in labels)
        {
            labelCounts[label] = labelCounts.GetValueOrDefault(label) + 1;
        }

        var occurrences = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < labels.Count; i++)
        {
            string label = labels[i];
            if (labelCounts[label] > 1)
            {
                int occurrence = occurrences.GetValueOrDefault(label) + 1;
                occurrences[label] = occurrence;
                label = label + " (" + occurrence.ToString(CultureInfo.InvariantCulture) + ")";
            }

            // A real title could collide with a generated label
            // ("AXN HD (Spain) (1)"): disambiguate with one more suffix
            // until the label is unique.
            string unique = label;
            int extra = 2;
            while (!used.Add(unique))
            {
                unique = label + " (" + extra.ToString(CultureInfo.InvariantCulture) + ")";
                extra++;
            }

            labels[i] = unique;
        }

        return labels.AsReadOnly();
    }

    private static string DisplayTitle(PlaylistEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Title) ? "Sin título" : entry.Title.Trim();

    private static bool IsTooGeneric(string baseName) =>
        GenericBaseNames.Contains(baseName)
        || (baseName.Length == 1 && !char.IsDigit(baseName[0]));

    // Normalized group for the key: lowercase, no accents, tokens joined
    // with "-", but WITHOUT removing quality or country tokens:
    // "España HD" and "España" are different playlist groups and must
    // not merge. Only case, accent, spacing, and punctuation
    // differences are equalized ("ESPAÑA" = "Espana"). No group means
    // an empty string: entries without a group group among themselves.
    internal static string NormalizeGroup(string? group) =>
        string.Join("-", Tokens(group));

    // Base name: accents are removed and the text is split into tokens
    // on everything that is not a letter or digit (the "+" stays
    // attached, "M+" -> "m+"); the country token "es" is removed in any
    // position, as are quality tokens (hd/fhd/uhd/4k/1080/720/sd/hevc),
    // the "opción" token of variant suffixes ("opción A"/"opción B"),
    // and a leading "tve" ("TVE LA 1 ES" -> "la1"). Loose variant
    // suffixes ("A"/"B") are removed only at the end of the title and
    // only when something else remains ("Antena 3 A" -> "antena3",
    // "A" -> "a"). The "tv" token is NOT removed
    // ("ES - Aragón TV" -> "aragontv").
    private static string BaseName(string? value)
    {
        List<string> tokens = Tokens(value);
        var kept = new List<string>(tokens.Count);
        for (int i = 0; i < tokens.Count; i++)
        {
            string current = tokens[i];
            if (current == "es"
                || QualityTokens.Contains(current)
                || current == "opcion"
                || (i == 0 && current == "tve"))
            {
                continue;
            }

            kept.Add(current);
        }

        while (kept.Count > 1 && kept[^1] is "a" or "b")
        {
            kept.RemoveAt(kept.Count - 1);
        }

        return string.Concat(kept);
    }

    // Normalized tokens: lowercase, no accents, split on everything
    // that is not a letter or digit. The "+" is kept as part of the
    // token ("M+" -> "m+", "M + HD" -> "m", "+", "hd") because it is
    // what tells "M+" apart from a generic "M".
    private static List<string> Tokens(string? value)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(value))
        {
            return tokens;
        }

        string normalized = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var letters = new StringBuilder(normalized.Length);
        foreach (char character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                letters.Append(character);
            }
        }

        var token = new StringBuilder();
        foreach (char character in letters.ToString())
        {
            if (char.IsLetterOrDigit(character) || character == '+')
            {
                token.Append(character);
            }
            else if (token.Length > 0)
            {
                tokens.Add(token.ToString());
                token.Clear();
            }
        }

        if (token.Length > 0)
        {
            tokens.Add(token.ToString());
        }

        return tokens;
    }

    // When the base name ends up empty (for example a title of "HD ES")
    // or too generic, the normalized title is used as-is, quality and
    // "+" included, so empty and generic names do not all group
    // together.
    private static string NormalizeFallback(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : new string(value.Trim().ToLowerInvariant().Where(character => char.IsLetterOrDigit(character) || character == '+').ToArray());
}
