using System.Collections.Immutable;

namespace AmiIptvParser;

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

    /// <summary>Grouping key of the series: its normalized group and base title, in the form <c>group:base-title</c>.</summary>
    public string Key { get; }

    /// <summary>Base title to display (see <see cref="SeriesGrouping.BaseTitle"/>).</summary>
    public string Title { get; }

    /// <summary>Artwork of the first episode that carries a logo, when any does.</summary>
    public string? LogoUrl { get; }

    /// <summary>Groups its episodes belong to: the single group of the series, or empty when its episodes carry no group.</summary>
    public ImmutableArray<string> Groups { get; }

    /// <summary>Seasons in ascending order, the seasonless bucket last.</summary>
    public ImmutableArray<SeriesSeasonItem> Seasons { get; }

    /// <summary>Episodes across every season.</summary>
    public int EpisodeCount { get; }
}
