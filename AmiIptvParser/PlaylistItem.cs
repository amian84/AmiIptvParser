using System.Collections.Immutable;

namespace AmiIptvParser;

/// <summary>
/// One displayable item of a <see cref="PlaylistCatalog"/> query: the
/// representative entry plus the variants that grouped into it and
/// matched the query filter. When grouping is off, or nothing
/// grouped, <see cref="Variants"/> holds just the representative.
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

    /// <summary>
    /// Variants of the item that matched the query filter, in playlist
    /// order. Never empty. Variants the filter left out are not
    /// included: searching "SD" returns the item with only its SD
    /// variant.
    /// </summary>
    public ImmutableArray<PlaylistEntry> Variants { get; }

    /// <summary>Whether the item has more than one variant to choose from.</summary>
    public bool HasVariants => Variants.Length > 1;

    /// <summary>
    /// Unique picker labels for the variants, in the same order (see
    /// <see cref="ChannelGrouping.VariantLabels"/>).
    /// </summary>
    public IReadOnlyList<string> VariantLabels => ChannelGrouping.VariantLabels(Variants);
}
