using System.Collections.Immutable;

namespace AmiIptvParser;

/// <summary>Order of the items a <see cref="PlaylistCatalog"/> query returns.</summary>
public enum PlaylistSortOrder
{
    /// <summary>Order of the entries in the playlist. Grouped items keep the position of their first variant.</summary>
    PlaylistOrder = 0,

    /// <summary>Alphabetical by title, ignoring case and accents.</summary>
    Title = 1,
}

/// <summary>
/// One windowed query over a <see cref="PlaylistCatalog"/>: the entries
/// of one kind, optionally restricted to a group, a title search, and
/// an application predicate, returned as the
/// <see cref="Skip"/>/<see cref="Take"/> window of the filtered,
/// grouped result. Filtering runs before grouping, so a search or a
/// predicate that matches any variant surfaces the item, represented
/// by its first matching variant.
/// </summary>
public sealed class PlaylistQuery
{
    /// <summary>Kind of entries to query. Defaults to <see cref="ContentKind.Live"/>.</summary>
    public ContentKind Kind { get; init; } = ContentKind.Live;

    /// <summary>
    /// Group name to restrict to, compared ordinally. Null or blank
    /// means every group.
    /// </summary>
    public string? Group { get; init; }

    /// <summary>
    /// Title text to search for inside the selected group, compared
    /// case-insensitively as a substring. Null or blank means no
    /// search.
    /// </summary>
    public string? SearchText { get; init; }

    /// <summary>
    /// Extra application filter applied to each entry before grouping,
    /// for example "is a favourite". Null means no extra filter.
    /// </summary>
    public Func<PlaylistEntry, bool>? Filter { get; init; }

    /// <summary>Items to skip from the start of the result. Must not be negative. Defaults to 0.</summary>
    public int Skip { get; init; }

    /// <summary>Maximum items to return. Must be positive. Defaults to 40.</summary>
    public int Take { get; init; } = 40;

    /// <summary>Order of the result. Defaults to <see cref="PlaylistSortOrder.PlaylistOrder"/>.</summary>
    public PlaylistSortOrder SortOrder { get; init; } = PlaylistSortOrder.PlaylistOrder;
}

/// <summary>
/// One windowed query over the series of a
/// <see cref="PlaylistCatalog"/>: series are always sorted
/// alphabetically by title, ignoring case and accents.
/// </summary>
public sealed class SeriesQuery
{
    /// <summary>
    /// Group name to restrict to, compared ordinally. A series is kept
    /// when any of its episodes belongs to the group. Null or blank
    /// means every group.
    /// </summary>
    public string? Group { get; init; }

    /// <summary>
    /// Series title text to search for, compared case-insensitively as
    /// a substring. Null or blank means no search.
    /// </summary>
    public string? SearchText { get; init; }

    /// <summary>Series to skip from the start of the result. Must not be negative. Defaults to 0.</summary>
    public int Skip { get; init; }

    /// <summary>Maximum series to return. Must be positive. Defaults to 40.</summary>
    public int Take { get; init; } = 40;
}

/// <summary>
/// One displayable item of a <see cref="PlaylistCatalog"/> query: the
/// representative entry plus every variant that grouped into it. When
/// grouping is off, or nothing grouped, <see cref="Variants"/> holds
/// just the representative.
/// </summary>
public sealed class PlaylistItem
{
    internal PlaylistItem(string key, ImmutableArray<PlaylistEntry> variants)
    {
        Key = key;
        Variants = variants;
    }

    /// <summary>
    /// Grouping key of the item (see
    /// <see cref="ChannelGrouping.GroupKey"/>). When grouping is off,
    /// the key of the single entry.
    /// </summary>
    public string Key { get; }

    /// <summary>The entry that represents the item: its first variant.</summary>
    public PlaylistEntry Entry => Variants[0];

    /// <summary>Every variant of the item, in playlist order. Never empty.</summary>
    public ImmutableArray<PlaylistEntry> Variants { get; }

    /// <summary>Whether the item has more than one variant to choose from.</summary>
    public bool HasVariants => Variants.Length > 1;

    /// <summary>
    /// Unique picker labels for the variants, in the same order (see
    /// <see cref="ChannelGrouping.VariantLabels"/>).
    /// </summary>
    public IReadOnlyList<string> VariantLabels => ChannelGrouping.VariantLabels(Variants);
}

/// <summary>One window of a <see cref="PlaylistCatalog"/> query.</summary>
public sealed class PlaylistPage
{
    internal PlaylistPage(ImmutableArray<PlaylistItem> items, int totalCount, int skip, int take)
    {
        Items = items;
        TotalCount = totalCount;
        Skip = skip;
        Take = take;
    }

    /// <summary>Items of this window. Only these were materialized.</summary>
    public ImmutableArray<PlaylistItem> Items { get; }

    /// <summary>Items in the whole filtered, grouped result, before windowing.</summary>
    public int TotalCount { get; }

    /// <summary>Items skipped from the start of the result.</summary>
    public int Skip { get; }

    /// <summary>Maximum items requested for this window.</summary>
    public int Take { get; }

    /// <summary>Whether more items exist after this window.</summary>
    public bool HasMore => Skip + Items.Length < TotalCount;
}

/// <summary>One season of a <see cref="SeriesItem"/>.</summary>
public sealed class SeriesSeasonItem
{
    internal SeriesSeasonItem(int? number, ImmutableArray<PlaylistEntry> episodes)
    {
        Number = number;
        Episodes = episodes;
    }

    /// <summary>
    /// Season number from the episode titles, or null for the bucket
    /// of episodes without a season code, which sorts last.
    /// </summary>
    public int? Number { get; }

    /// <summary>Episodes of the season, by episode number and then by title.</summary>
    public ImmutableArray<PlaylistEntry> Episodes { get; }
}

/// <summary>One series of a <see cref="PlaylistCatalog"/>: its seasons and episodes.</summary>
public sealed class SeriesItem
{
    internal SeriesItem(
        string key,
        string title,
        string? logoUrl,
        ImmutableArray<string> groups,
        ImmutableArray<SeriesSeasonItem> seasons)
    {
        Key = key;
        Title = title;
        LogoUrl = logoUrl;
        Groups = groups;
        Seasons = seasons;
        EpisodeCount = seasons.Sum(season => season.Episodes.Length);
    }

    /// <summary>Grouping key of the series: its normalized base title.</summary>
    public string Key { get; }

    /// <summary>Base title to display (see <see cref="SeriesGrouping.BaseTitle"/>).</summary>
    public string Title { get; }

    /// <summary>Artwork of the first episode that carries a logo, when any does.</summary>
    public string? LogoUrl { get; }

    /// <summary>Distinct groups its episodes belong to, in first-seen order.</summary>
    public ImmutableArray<string> Groups { get; }

    /// <summary>Seasons in ascending order, the seasonless bucket last.</summary>
    public ImmutableArray<SeriesSeasonItem> Seasons { get; }

    /// <summary>Episodes across every season.</summary>
    public int EpisodeCount { get; }
}

/// <summary>One window of a <see cref="PlaylistCatalog"/> series query.</summary>
public sealed class SeriesPage
{
    internal SeriesPage(ImmutableArray<SeriesItem> items, int totalCount, int skip, int take)
    {
        Items = items;
        TotalCount = totalCount;
        Skip = skip;
        Take = take;
    }

    /// <summary>Series of this window.</summary>
    public ImmutableArray<SeriesItem> Items { get; }

    /// <summary>Series in the whole filtered result, before windowing.</summary>
    public int TotalCount { get; }

    /// <summary>Series skipped from the start of the result.</summary>
    public int Skip { get; }

    /// <summary>Maximum series requested for this window.</summary>
    public int Take { get; }

    /// <summary>Whether more series exist after this window.</summary>
    public bool HasMore => Skip + Items.Length < TotalCount;
}
