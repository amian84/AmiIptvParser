namespace AmiIptvParser;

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
