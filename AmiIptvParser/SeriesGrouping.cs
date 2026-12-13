using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AmiIptvParser;

/// <summary>
/// Grouping of episodes by series: a single item per base title and
/// group ("Sausage Party: Foodtopia (2024) S01E03" and "... S01E04"
/// are the same series), with its seasons (from the Sxx in the title)
/// and its episodes in order. The group is part of the key, as in
/// <see cref="ChannelGrouping"/>: the same series repeated in two
/// groups (for example a Spanish and an English one) stays as two
/// items, so episodes of one group never mix into the other. M3U
/// data only, no external metadata. Pure, testable functions.
/// </summary>
public static partial class SeriesGrouping
{
    // Quality/language/country words removed from the end of the title
    // ("Queen of the South - English", "Elite FHD", "Show S01E01 ES").
    // Only at the end: "en" or "es" inside the title are not touched.
    private static readonly string[] TrailingNoiseWords =
    [
        "hd", "fhd", "uhd", "4k", "sd", "hevc",
        "1080p", "720p", "1080", "720",
        "english", "spanish", "castellano", "latino", "vostfr", "multi", "sub",
        "es",
    ];

    /// <summary>
    /// Base title to display: the year in parentheses, bracketed
    /// groups, the SxxEyy code (or Sxx alone), and the
    /// quality/language/country words at the end are removed, along
    /// with the separators left loose (" - ", ":"). A loose episode
    /// suffix ("E1", "T1 E1", "Capítulo 1") at the end of the title,
    /// after the base title, is also removed: "Aquellos maravillosos
    /// años E1" is the series "Aquellos maravillosos años". Only at
    /// the end and only when a base title remains: a title that is
    /// just "E1" is not emptied. The rest is kept as-is, with its
    /// capitalization ("Sausage Party: Foodtopia (2024) S01E03" becomes
    /// "Sausage Party: Foodtopia").
    /// </summary>
    /// <param name="title">Episode title. Null or blank gives an empty string.</param>
    /// <returns>The base title of the series.</returns>
    public static string BaseTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        string cleaned = BracketPattern().Replace(title.Trim(), string.Empty);
        cleaned = YearPattern().Replace(cleaned, string.Empty);
        cleaned = SeasonEpisodePattern().Replace(cleaned, string.Empty);
        cleaned = SeasonOnlyPattern().Replace(cleaned, string.Empty);
        cleaned = SeasonEpisodeTPattern().Replace(cleaned, string.Empty);
        cleaned = ChapterPattern().Replace(cleaned, string.Empty);
        cleaned = StripTrailingNoise(cleaned);
        cleaned = StripSuffix(cleaned, BareEpisodeSuffixPattern());
        cleaned = StripSuffix(cleaned, SeasonOnlyTSuffixPattern());
        cleaned = StripTrailingNoise(cleaned);
        cleaned = WhitespacePattern().Replace(cleaned, " ").Trim();
        cleaned = cleaned.Trim(' ', '-', ':', '·', '|', '.');
        return WhitespacePattern().Replace(cleaned, " ").Trim();
    }

    /// <summary>
    /// Season of the episode, from the Sxx in the title ("S04E02"
    /// gives 4, "Show S02" gives 2) or from the Txx ("Show T1 E1"
    /// gives 1, "Show T2" gives 2). Null when the title carries no
    /// season code.
    /// </summary>
    /// <param name="title">Episode title.</param>
    /// <returns>The season number, or null.</returns>
    public static int? SeasonNumber(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        Match match = SeasonEpisodePattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int season))
        {
            return season;
        }

        match = SeasonOnlyPattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out season))
        {
            return season;
        }

        match = SeasonEpisodeTPattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out season))
        {
            return season;
        }

        match = SeasonOnlyTPattern().Match(title);
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out season)
            ? season
            : null;
    }

    /// <summary>
    /// Episode within the season, from the Eyy in the title ("S04E02"
    /// gives 2, "Show T1 E1" gives 1) or from the loose suffix
    /// ("Show E1" gives 1, "Show Capítulo 1" gives 1). Null when the
    /// title carries no episode number.
    /// </summary>
    /// <param name="title">Episode title.</param>
    /// <returns>The episode number, or null.</returns>
    public static int? EpisodeNumber(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        Match match = SeasonEpisodePattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int episode))
        {
            return episode;
        }

        match = SeasonEpisodeTPattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out episode))
        {
            return episode;
        }

        match = ChapterPattern().Match(title);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out episode))
        {
            return episode;
        }

        match = BareEpisodePattern().Match(title);
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out episode)
            ? episode
            : null;
    }

    // Groups episodes by base title, sorted alphabetically by title
    // (case and accents ignored). Within each series, seasons go in
    // ascending order and episodes without SxxEyy go to a seasonless
    // bucket at the end; within each season, episodes go by episode
    // number and then by title. The series artwork is the first
    // episode logo that is present.
    internal static List<SeriesItem> GroupEpisodes(IEnumerable<PlaylistEntry> episodes)
    {
        var groups = new Dictionary<string, List<PlaylistEntry>>(StringComparer.Ordinal);
        var order = new List<string>();
        var displayTitles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (PlaylistEntry episode in episodes.Where(entry => entry.Kind is ContentKind.Episode))
        {
            string key = GroupKey(episode);
            if (!groups.TryGetValue(key, out List<PlaylistEntry>? group))
            {
                group = [];
                groups[key] = group;
                order.Add(key);
                displayTitles[key] = BaseTitle(episode.Title);
            }

            group.Add(episode);
        }

        var result = new List<SeriesItem>(order.Count);
        foreach (string key in order)
        {
            List<PlaylistEntry> group = groups[key];
            string displayTitle = displayTitles[key];
            if (string.IsNullOrWhiteSpace(displayTitle))
            {
                displayTitle = group[0].Title;
            }

            string? logoUrl = group.Select(entry => entry.LogoUrl).FirstOrDefault(logo => !string.IsNullOrWhiteSpace(logo));
            string[] groupNames = group
                .Select(entry => entry.Group)
                .OfType<string>()
                .Where(groupName => !string.IsNullOrWhiteSpace(groupName))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            result.Add(new SeriesItem(
                key,
                displayTitle,
                logoUrl,
                [.. groupNames],
                [.. BuildSeasons(group)]));
        }

        result.Sort(static (left, right) =>
        {
            int byTitle = TitleSorting.Compare(left.Title, right.Title);
            return byTitle != 0 ? byTitle : string.CompareOrdinal(left.Key, right.Key);
        });
        return result;
    }

    private static List<SeriesSeasonItem> BuildSeasons(List<PlaylistEntry> episodes)
    {
        var bySeason = new Dictionary<int, List<PlaylistEntry>>();
        var seasonOrder = new List<int>();
        List<PlaylistEntry>? seasonless = null;
        foreach (PlaylistEntry episode in episodes)
        {
            int? season = SeasonNumber(episode.Title);
            if (season is null)
            {
                seasonless ??= [];
                seasonless.Add(episode);
                continue;
            }

            if (!bySeason.TryGetValue(season.Value, out List<PlaylistEntry>? seasonEpisodes))
            {
                seasonEpisodes = [];
                bySeason[season.Value] = seasonEpisodes;
                seasonOrder.Add(season.Value);
            }

            seasonEpisodes.Add(episode);
        }

        var seasons = new List<SeriesSeasonItem>(seasonOrder.Count + (seasonless is null ? 0 : 1));
        foreach (int season in seasonOrder.OrderBy(number => number))
        {
            seasons.Add(new SeriesSeasonItem(season, [.. SortEpisodes(bySeason[season])]));
        }

        if (seasonless is not null)
        {
            seasons.Add(new SeriesSeasonItem(null, [.. SortEpisodes(seasonless)]));
        }

        return seasons;
    }

    // Episodes of a season by episode number and then by title;
    // episodes without Eyy go last.
    private static List<PlaylistEntry> SortEpisodes(List<PlaylistEntry> episodes)
    {
        var numbered = episodes
            .Select(entry => (Entry: entry, Number: EpisodeNumber(entry.Title) ?? int.MaxValue))
            .ToList();
        numbered.Sort(static (left, right) =>
        {
            int byEpisode = left.Number.CompareTo(right.Number);
            return byEpisode != 0
                ? byEpisode
                : string.Compare(left.Entry.Title, right.Entry.Title, StringComparison.OrdinalIgnoreCase);
        });
        return [.. numbered.Select(item => item.Entry)];
    }

    // Grouping key: the normalized group plus the normalized base
    // title (no accents, no case, letters and digits only), in the
    // form "group:base-title". When the base title ends up empty, the
    // title as-is is used so empty titles do not all group together.
    private static string GroupKey(PlaylistEntry episode)
    {
        string key = NormalizeKey(BaseTitle(episode.Title));
        if (string.IsNullOrWhiteSpace(key))
        {
            key = NormalizeKey(episode.Title);
            if (string.IsNullOrWhiteSpace(key))
            {
                key = "sin-titulo";
            }
        }

        return ChannelGrouping.NormalizeGroup(episode.Group) + ":" + key;
    }

    private static string NormalizeKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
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

        return new string(letters.ToString().Where(char.IsLetterOrDigit).ToArray());
    }

    // Removes a suffix at the end of the title only when a base title
    // remains: "Show E1" becomes "Show", but "E1" stays "E1" so the
    // title is not emptied and empty titles do not all group together.
    private static string StripSuffix(string value, Regex pattern)
    {
        string stripped = pattern.Replace(value, string.Empty).Trim();
        return string.IsNullOrWhiteSpace(stripped) ? value : stripped;
    }

    // Removes trailing noise words and separators in a loop
    // ("Show FHD ES" becomes "Show", "Show - English" becomes "Show").
    private static string StripTrailingNoise(string value)
    {
        string cleaned = value.Trim();
        while (true)
        {
            string trimmed = cleaned.TrimEnd(' ', '-', ':', '·', '|', '.');
            int lastSpace = trimmed.LastIndexOfAny([' ', '-', ':', '·', '|', '.']);
            string lastWord = lastSpace < 0 ? trimmed : trimmed[(lastSpace + 1)..];
            if (lastWord.Length == 0 || !TrailingNoiseWords.Contains(lastWord, StringComparer.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            cleaned = lastSpace < 0 ? string.Empty : trimmed[..lastSpace];
        }
    }

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex BracketPattern();

    [GeneratedRegex(@"\((?:19|20)\d{2}\)")]
    private static partial Regex YearPattern();

    [GeneratedRegex(@"S(\d{1,2})E(\d{1,3})", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonEpisodePattern();

    [GeneratedRegex(@"S(\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonOnlyPattern();

    // Spanish season format: "T1 E1" or "T1E1" (group 1: season,
    // group 2: episode). Only applies when the T is followed by the
    // episode number; the T of other words does not match because
    // the Eyy is required behind it.
    [GeneratedRegex(@"\bT(\d{1,2})\s*E(\d{1,3})", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonEpisodeTPattern();

    // Loose Spanish season at the end: "Show T1" (group 1: season).
    [GeneratedRegex(@"\bT(\d{1,2})\b", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonOnlyTPattern();

    // Spanish season suffix at the end, after removing noise:
    // "Show T1" becomes "Show". Requires a separator before the T and
    // nothing behind it.
    [GeneratedRegex(@"[\s\-:]+T(\d{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex SeasonOnlyTSuffixPattern();

    // Loose episode without season: "Show E1" (group 1: episode). The
    // word boundary before the E avoids matching the E inside a number
    // ("2E1" does not match) and the one after avoids "E12B".
    [GeneratedRegex(@"\bE(\d{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex BareEpisodePattern();

    // Loose episode suffix at the end, after removing noise:
    // "Show E1" becomes "Show". Requires a separator before the E and
    // nothing behind it.
    [GeneratedRegex(@"[\s\-:]+E(\d{1,3})$", RegexOptions.IgnoreCase)]
    private static partial Regex BareEpisodeSuffixPattern();

    // Episode as chapter: "Show Capítulo 1" or "Show Capitulo 1"
    // (group 1: episode).
    [GeneratedRegex(@"Cap[ií]tulo\.?\s+(\d{1,3})", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
