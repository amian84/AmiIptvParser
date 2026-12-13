namespace AmiIptvParser;

/// <summary>Order of the items a <see cref="PlaylistCatalog"/> query returns.</summary>
public enum PlaylistSortOrder
{
    /// <summary>Order of the entries in the playlist. Grouped items keep the position of their first variant.</summary>
    PlaylistOrder = 0,

    /// <summary>Alphabetical by title, ignoring case and accents.</summary>
    Title = 1,
}
