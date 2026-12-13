using Microsoft.Extensions.Logging;

namespace AmiIptvParser;

/// <summary>
/// Loads a <see cref="PlaylistCatalog"/>: from a playlist URL
/// (download and parse) or from the JSON file a catalog exported
/// earlier (the local copy, already processed). When to refresh is
/// the application's decision: it calls the URL overload to refresh
/// and the JSON overload to enter with its local copy, and it stores
/// the exported JSON wherever its cache lives. The loader keeps no
/// state between calls and never logs a playlist URL.
/// </summary>
public sealed class PlaylistLoader
{
    private readonly PlaylistClient _client;
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates a loader.</summary>
    /// <param name="httpClient">Caller-owned client. Timeouts and handlers belong to it.</param>
    /// <param name="clientOptions">
    /// Request settings for the URL load. Null selects
    /// <see cref="PlaylistClientOptions.Default"/>.
    /// </param>
    /// <param name="logger">Optional logger. The playlist URI is not written to logs.</param>
    /// <param name="timeProvider">
    /// Clock that stamps <see cref="PlaylistCatalog.LoadedAt"/> on each
    /// load. Null selects <see cref="TimeProvider.System"/>.
    /// </param>
    public PlaylistLoader(
        HttpClient httpClient,
        PlaylistClientOptions? clientOptions = null,
        ILogger<PlaylistLoader>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _client = new PlaylistClient(httpClient, clientOptions, logger);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Downloads <paramref name="url"/>, parses it, and returns the
    /// processed catalog, stamped with the current time. A non-success
    /// status throws <see cref="HttpRequestException"/> and the body
    /// is not parsed.
    /// </summary>
    /// <param name="url">Absolute playlist URI.</param>
    /// <param name="options">Display options for the catalog. Null selects the defaults.</param>
    /// <param name="cancellationToken">Cancels the download and the parse.</param>
    /// <returns>The processed catalog.</returns>
    public async Task<PlaylistCatalog> LoadAsync(
        Uri url,
        PlaylistCatalogOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        M3uPlaylist playlist = await _client.LoadAsync(url, cancellationToken).ConfigureAwait(false);
        return new PlaylistCatalog(playlist, options, _timeProvider.GetUtcNow());
    }

    /// <summary>
    /// Loads the local copy: reads the JSON file a catalog exported
    /// with <see cref="PlaylistCatalog.ExportJson"/> and rebuilds the
    /// catalog without parsing M3U. The exported stamp becomes
    /// <see cref="PlaylistCatalog.LoadedAt"/>, so the application can
    /// tell whether the copy is stale.
    /// </summary>
    /// <param name="jsonPath">Path of the exported JSON file.</param>
    /// <param name="options">Display options for the catalog. Null selects the defaults.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The processed catalog.</returns>
    public static async Task<PlaylistCatalog> LoadJsonFileAsync(
        string jsonPath,
        PlaylistCatalogOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonPath);
        await using var stream = new FileStream(
            jsonPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);
        return await LoadJsonAsync(stream, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Loads the local copy from a stream of exported JSON the caller
    /// owns and disposes, without parsing M3U.
    /// </summary>
    /// <param name="stream">Stream holding the exported JSON.</param>
    /// <param name="options">Display options for the catalog. Null selects the defaults.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The processed catalog.</returns>
    public static async Task<PlaylistCatalog> LoadJsonAsync(
        Stream stream,
        PlaylistCatalogOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        (M3uPlaylist playlist, DateTimeOffset? exportedAt) =
            await PlaylistJson.DeserializeAsync(stream, cancellationToken).ConfigureAwait(false);
        return new PlaylistCatalog(playlist, options, exportedAt);
    }

    /// <summary>
    /// Rebuilds a catalog from exported JSON text, without parsing
    /// M3U.
    /// </summary>
    /// <param name="json">JSON a catalog exported.</param>
    /// <param name="options">Display options for the catalog. Null selects the defaults.</param>
    /// <returns>The processed catalog.</returns>
    public static PlaylistCatalog FromJson(string json, PlaylistCatalogOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        (M3uPlaylist playlist, DateTimeOffset? exportedAt) = PlaylistJson.Deserialize(json);
        return new PlaylistCatalog(playlist, options, exportedAt);
    }
}
