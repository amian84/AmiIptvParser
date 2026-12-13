namespace AmiIptvParser;

/// <summary>
/// Display configuration for a <see cref="PlaylistCatalog"/>. The
/// application owns its settings storage and passes the values it read
/// as these options; the library only applies them. Defaults match the
/// usual player settings: repeated channels grouped, separators
/// hidden, adult content shown.
/// </summary>
public sealed record PlaylistCatalogOptions
{
    /// <summary>
    /// Group repeated channels into a single item with variants (see
    /// <see cref="ChannelGrouping"/>). Defaults to true. When false,
    /// every entry is its own item.
    /// </summary>
    public bool GroupRepeatedChannels { get; init; } = true;

    /// <summary>
    /// Hide separator entries (see <see cref="ChannelSeparators"/>)
    /// from groups and queries. Defaults to true.
    /// </summary>
    public bool HideSeparators { get; init; } = true;

    /// <summary>
    /// Hide entries whose group is adult content (see
    /// <see cref="AdultContentFilter"/>) from groups and queries.
    /// Defaults to false.
    /// </summary>
    public bool HideAdultContent { get; init; }

    /// <summary>Options with every default applied.</summary>
    public static PlaylistCatalogOptions Default { get; } = new();
}
