using System.Collections.Immutable;

namespace AmiIptvParser;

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
