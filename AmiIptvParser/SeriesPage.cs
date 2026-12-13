using System.Collections.Immutable;

namespace AmiIptvParser;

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
