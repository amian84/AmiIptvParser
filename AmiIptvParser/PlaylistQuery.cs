namespace AmiIptvParser;

/// <summary>
/// One windowed query over a <see cref="PlaylistCatalog"/>: the entries
/// of one kind, optionally restricted to a group, a title search, and
/// an application predicate, returned as the
/// <see cref="Skip"/>/<see cref="Take"/> window of the filtered,
/// grouped result. Filtering runs before grouping, so a search or a
/// predicate that matches any variant surfaces the item, represented
/// by its first matching variant, and the item carries only the
/// variants that matched the filter.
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
