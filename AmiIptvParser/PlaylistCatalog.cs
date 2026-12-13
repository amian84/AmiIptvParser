using System.Collections.Immutable;

namespace AmiIptvParser;

/// <summary>
/// A processed playlist ready to display: the common engine every
/// application shares. It applies the display options it was created
/// with (grouping repeated channels, hiding separators, hiding adult
/// content) and answers windowed queries, so an application only
/// creates its own row objects for the items on screen instead of one
/// per entry of a playlist that may hold hundreds of thousands.
/// Create it from a parsed playlist, or load it with
/// <see cref="PlaylistLoader"/> from a URL or from the JSON this
/// catalog exports. Queries are thread-safe; the catalog never
/// changes after creation.
/// </summary>
public sealed class PlaylistCatalog
{
    // Grouping keys are kept in a memory cache with a sliding
    // five-minute TTL: repeated grouped queries (scrolling, searching)
    // reuse them instead of recomputing one key per entry, and after
    // five minutes without a grouped query they are dropped so a
    // catalog that lives for the whole session does not hold one
    // string per entry forever.
    private static readonly TimeSpan DefaultGroupKeysCacheTtl = TimeSpan.FromMinutes(5);

    private readonly ImmutableArray<PlaylistEntry> _entries;
    private readonly int[][] _byKind;
    private readonly bool[] _displayable;
    private readonly ImmutableArray<string>[] _groupsByKind;
    private readonly ImmutableArray<string> _allGroups;
    private readonly TimeSpan _groupKeysCacheTtl;
    private readonly Lock _groupKeysLock = new();
    private readonly Lazy<SeriesIndex> _series;
    private string[]? _groupKeys;
    private Timer? _groupKeysTimer;
    private long _groupKeysDeadline;

    /// <summary>Creates a catalog over a parsed playlist.</summary>
    /// <param name="playlist">Parsed playlist. Kept as-is; entries are not copied.</param>
    /// <param name="options">Display options. Null selects <see cref="PlaylistCatalogOptions.Default"/>.</param>
    /// <param name="loadedAt">
    /// When the playlist was obtained, when the application tracks it.
    /// Written to the exported JSON and read back from it, so the
    /// application can decide whether its local copy is stale.
    /// </param>
    public PlaylistCatalog(
        M3uPlaylist playlist,
        PlaylistCatalogOptions? options = null,
        DateTimeOffset? loadedAt = null)
        : this(playlist, options, loadedAt, DefaultGroupKeysCacheTtl)
    {
    }

    internal PlaylistCatalog(
        M3uPlaylist playlist,
        PlaylistCatalogOptions? options,
        DateTimeOffset? loadedAt,
        TimeSpan groupKeysCacheTtl)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        _groupKeysCacheTtl = groupKeysCacheTtl;
        Playlist = playlist;
        Options = options ?? PlaylistCatalogOptions.Default;
        LoadedAt = loadedAt;
        _entries = playlist.Entries;

        var byKind = new List<int>[3];
        for (int i = 0; i < byKind.Length; i++)
        {
            byKind[i] = [];
        }

        _displayable = new bool[_entries.Length];
        var adultByGroup = new Dictionary<string, bool>(StringComparer.Ordinal);
        for (int i = 0; i < _entries.Length; i++)
        {
            PlaylistEntry entry = _entries[i];
            if (!Enum.IsDefined(entry.Kind))
            {
                throw new ArgumentException(
                    $"Entry {entry.Number} has an unknown content kind.",
                    nameof(playlist));
            }

            byKind[(int)entry.Kind].Add(i);
            _displayable[i] = IsDisplayable(entry, adultByGroup);
        }

        _byKind = new int[byKind.Length][];
        _groupsByKind = new ImmutableArray<string>[byKind.Length];
        for (int i = 0; i < byKind.Length; i++)
        {
            _byKind[i] = [.. byKind[i]];
            _groupsByKind[i] = DistinctGroups(_byKind[i]);
        }

        _allGroups = DistinctGroups(Enumerable.Range(0, _entries.Length));
        _series = new Lazy<SeriesIndex>(BuildSeriesIndex);
    }

    /// <summary>The parsed playlist this catalog was created over.</summary>
    public M3uPlaylist Playlist { get; }

    /// <summary>Display options this catalog applies.</summary>
    public PlaylistCatalogOptions Options { get; }

    /// <summary>
    /// When the playlist was obtained, when known: set by
    /// <see cref="PlaylistLoader"/> on load and carried through the
    /// exported JSON.
    /// </summary>
    public DateTimeOffset? LoadedAt { get; }

    /// <summary>Entries in the playlist, before any display filtering.</summary>
    public int EntryCount => _entries.Length;

    /// <summary>
    /// Distinct group names that hold at least one displayable entry,
    /// in first-seen order. Blank groups are skipped, and adult groups
    /// are skipped when the options hide adult content.
    /// </summary>
    /// <param name="kind">Restrict to groups holding entries of this kind. Null means every kind.</param>
    /// <returns>Group names.</returns>
    public ImmutableArray<string> Groups(ContentKind? kind = null)
    {
        if (kind is null)
        {
            return _allGroups;
        }

        ValidateKind(kind.Value);
        return _groupsByKind[(int)kind.Value];
    }

    /// <summary>
    /// Distinct group names that hold at least one series, in
    /// first-seen order.
    /// </summary>
    /// <returns>Group names.</returns>
    public ImmutableArray<string> SeriesGroups() => _series.Value.Groups;

    /// <summary>
    /// Runs a windowed query: filters the entries of one kind by group,
    /// title search, and the optional application predicate, groups
    /// repeated channels when the options say so, and returns only the
    /// requested window of items plus the total. Filtering runs before
    /// grouping, so a match on any variant surfaces its item, which
    /// carries only the variants that matched the filter.
    /// </summary>
    /// <param name="query">Query to run.</param>
    /// <returns>The requested window and the total item count.</returns>
    public PlaylistPage Query(PlaylistQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        ValidateKind(query.Kind);
        if (!Enum.IsDefined(query.SortOrder))
        {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                query.SortOrder,
                "Unknown sort order.");
        }

        ValidateWindow(query.Skip, query.Take);

        List<int> matching = MatchingIndices(query);
        return Options.GroupRepeatedChannels
            ? GroupedPage(matching, query)
            : UngroupedPage(matching, query);
    }

    /// <summary>
    /// Runs a windowed query over the series grouped from the
    /// episodes, sorted alphabetically by title.
    /// </summary>
    /// <param name="query">Query to run.</param>
    /// <returns>The requested window and the total series count.</returns>
    public SeriesPage QuerySeries(SeriesQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        ValidateWindow(query.Skip, query.Take);

        string? group = string.IsNullOrWhiteSpace(query.Group) ? null : query.Group;
        bool search = !string.IsNullOrWhiteSpace(query.SearchText);
        var window = ImmutableArray.CreateBuilder<SeriesItem>(
            Math.Min(query.Take, _series.Value.Items.Count));
        int total = 0;
        foreach (SeriesItem series in _series.Value.Items)
        {
            if (group is not null && !series.Groups.Contains(group, StringComparer.Ordinal))
            {
                continue;
            }

            if (search && !series.Title.Contains(query.SearchText!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (total >= query.Skip && window.Count < query.Take)
            {
                window.Add(series);
            }

            total++;
        }

        return new SeriesPage(window.ToImmutable(), total, query.Skip, query.Take);
    }

    /// <summary>
    /// Exports the processed playlist as compact JSON. The application
    /// stores it wherever its local cache lives and later passes the
    /// file back to <see cref="PlaylistLoader.LoadJsonFileAsync(string, PlaylistCatalogOptions?, CancellationToken)"/>,
    /// which rebuilds the catalog without parsing M3U again.
    /// </summary>
    /// <returns>The JSON form of the playlist.</returns>
    public string ExportJson() => PlaylistJson.Serialize(Playlist, LoadedAt);

    /// <summary>
    /// Exports the processed playlist as compact JSON to a stream the
    /// caller owns and disposes.
    /// </summary>
    /// <param name="stream">Stream to write to.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the JSON is written.</returns>
    public Task ExportJsonAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return PlaylistJson.SerializeAsync(Playlist, LoadedAt, stream, cancellationToken);
    }

    private bool IsDisplayable(PlaylistEntry entry, Dictionary<string, bool> adultByGroup)
    {
        if (Options.HideSeparators && ChannelSeparators.IsSeparator(entry.Title))
        {
            return false;
        }

        if (!Options.HideAdultContent || string.IsNullOrWhiteSpace(entry.Group))
        {
            return true;
        }

        if (!adultByGroup.TryGetValue(entry.Group, out bool adult))
        {
            adult = AdultContentFilter.IsAdultGroup(entry.Group);
            adultByGroup[entry.Group] = adult;
        }

        return !adult;
    }

    private ImmutableArray<string> DistinctGroups(IEnumerable<int> indices)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var groups = ImmutableArray.CreateBuilder<string>();
        foreach (int index in indices)
        {
            if (!_displayable[index])
            {
                continue;
            }

            string? group = _entries[index].Group;
            if (!string.IsNullOrWhiteSpace(group) && seen.Add(group))
            {
                groups.Add(group);
            }
        }

        return groups.ToImmutable();
    }

    private List<int> MatchingIndices(PlaylistQuery query)
    {
        string? group = string.IsNullOrWhiteSpace(query.Group) ? null : query.Group;
        bool search = !string.IsNullOrWhiteSpace(query.SearchText);
        var matching = new List<int>();
        foreach (int index in _byKind[(int)query.Kind])
        {
            if (!_displayable[index])
            {
                continue;
            }

            PlaylistEntry entry = _entries[index];
            if (group is not null && !string.Equals(entry.Group, group, StringComparison.Ordinal))
            {
                continue;
            }

            if (search && !entry.Title.Contains(query.SearchText!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (query.Filter is not null && !query.Filter(entry))
            {
                continue;
            }

            matching.Add(index);
        }

        return matching;
    }

    private PlaylistPage UngroupedPage(List<int> matching, PlaylistQuery query)
    {
        if (query.SortOrder is PlaylistSortOrder.Title)
        {
            matching.Sort((left, right) => CompareTitles(left, right));
        }

        var window = ImmutableArray.CreateBuilder<PlaylistItem>(
            Math.Min(query.Take, Math.Max(0, matching.Count - query.Skip)));
        for (int i = query.Skip; i < matching.Count && window.Count < query.Take; i++)
        {
            PlaylistEntry entry = _entries[matching[i]];
            window.Add(new PlaylistItem(ChannelGrouping.GroupKey(entry), [entry]));
        }

        return new PlaylistPage(window.ToImmutable(), matching.Count, query.Skip, query.Take);
    }

    private PlaylistPage GroupedPage(List<int> matching, PlaylistQuery query)
    {
        string[] keys = GetGroupKeys();

        // First pass: one slot per item, in first-seen order, holding
        // the representative index. Variant lists are only built for
        // the slots inside the requested window, so a window over a
        // huge playlist materializes only its own items.
        var slotByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var representatives = new List<int>();
        foreach (int index in matching)
        {
            string key = keys[index];
            if (!slotByKey.ContainsKey(key))
            {
                slotByKey[key] = representatives.Count;
                representatives.Add(index);
            }
        }

        List<int> slots = Enumerable.Range(0, representatives.Count).ToList();
        if (query.SortOrder is PlaylistSortOrder.Title)
        {
            slots.Sort((left, right) => CompareTitles(representatives[left], representatives[right]));
        }

        var windowSlots = new List<int>(Math.Min(query.Take, Math.Max(0, slots.Count - query.Skip)));
        var windowPositionByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = query.Skip; i < slots.Count && windowSlots.Count < query.Take; i++)
        {
            int slot = slots[i];
            windowPositionByKey[keys[representatives[slot]]] = windowSlots.Count;
            windowSlots.Add(slot);
        }

        var variantsByWindow = new List<PlaylistEntry>[windowSlots.Count];
        for (int i = 0; i < variantsByWindow.Length; i++)
        {
            variantsByWindow[i] = [];
        }

        foreach (int index in matching)
        {
            if (windowPositionByKey.TryGetValue(keys[index], out int position))
            {
                variantsByWindow[position].Add(_entries[index]);
            }
        }

        var window = ImmutableArray.CreateBuilder<PlaylistItem>(windowSlots.Count);
        for (int i = 0; i < windowSlots.Count; i++)
        {
            string key = keys[representatives[windowSlots[i]]];
            window.Add(new PlaylistItem(key, [.. variantsByWindow[i]]));
        }

        return new PlaylistPage(window.ToImmutable(), representatives.Count, query.Skip, query.Take);
    }

    private int CompareTitles(int left, int right)
    {
        int byTitle = TitleSorting.Compare(_entries[left].Title, _entries[right].Title);
        return byTitle != 0 ? byTitle : left.CompareTo(right);
    }

    internal bool IsGroupKeysCached
    {
        get
        {
            lock (_groupKeysLock)
            {
                return _groupKeys is not null;
            }
        }
    }

    private string[] GetGroupKeys()
    {
        lock (_groupKeysLock)
        {
            _groupKeys ??= BuildGroupKeys();
            _groupKeysDeadline = Environment.TickCount64 + (long)_groupKeysCacheTtl.TotalMilliseconds;
            if (_groupKeysTimer is null)
            {
                // The timer holds the catalog weakly: an abandoned
                // catalog (the application refreshed and dropped it)
                // is not kept alive by its own cache timer.
                var state = new GroupKeysTimerState(this);
                state.Timer = new Timer(
                    ExpireGroupKeys,
                    state,
                    _groupKeysCacheTtl,
                    Timeout.InfiniteTimeSpan);
                _groupKeysTimer = state.Timer;
            }
            else
            {
                _groupKeysTimer.Change(_groupKeysCacheTtl, Timeout.InfiniteTimeSpan);
            }

            return _groupKeys;
        }
    }

    private static void ExpireGroupKeys(object? state)
    {
        var timerState = (GroupKeysTimerState)state!;
        if (timerState.Catalog.TryGetTarget(out PlaylistCatalog? catalog))
        {
            catalog.ExpireGroupKeys();
        }
        else
        {
            timerState.Timer?.Dispose();
        }
    }

    private void ExpireGroupKeys()
    {
        lock (_groupKeysLock)
        {
            long remaining = _groupKeysDeadline - Environment.TickCount64;
            if (remaining > 0)
            {
                // A grouped query renewed the TTL after this firing
                // was already queued: wait for the new deadline.
                _groupKeysTimer?.Change(
                    TimeSpan.FromMilliseconds(remaining),
                    Timeout.InfiniteTimeSpan);
                return;
            }

            _groupKeys = null;
            _groupKeysTimer?.Dispose();
            _groupKeysTimer = null;
        }
    }

    private string[] BuildGroupKeys()
    {
        var keys = new string[_entries.Length];
        for (int i = 0; i < _entries.Length; i++)
        {
            keys[i] = ChannelGrouping.GroupKey(_entries[i]);
        }

        return keys;
    }

    private SeriesIndex BuildSeriesIndex()
    {
        var episodes = new List<PlaylistEntry>();
        foreach (int index in _byKind[(int)ContentKind.Episode])
        {
            if (_displayable[index])
            {
                episodes.Add(_entries[index]);
            }
        }

        List<SeriesItem> items = SeriesGrouping.GroupEpisodes(episodes);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var groups = ImmutableArray.CreateBuilder<string>();
        foreach (SeriesItem series in items)
        {
            foreach (string group in series.Groups)
            {
                if (seen.Add(group))
                {
                    groups.Add(group);
                }
            }
        }

        return new SeriesIndex(items, groups.ToImmutable());
    }

    private static void ValidateKind(ContentKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown content kind.");
        }
    }

    private static void ValidateWindow(int skip, int take)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);
    }

    private sealed record SeriesIndex(List<SeriesItem> Items, ImmutableArray<string> Groups);

    private sealed class GroupKeysTimerState(PlaylistCatalog catalog)
    {
        public WeakReference<PlaylistCatalog> Catalog { get; } = new(catalog);

        public Timer? Timer { get; set; }
    }
}
