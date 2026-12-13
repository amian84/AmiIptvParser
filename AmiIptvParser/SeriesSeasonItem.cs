using System.Collections.Immutable;

namespace AmiIptvParser;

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
