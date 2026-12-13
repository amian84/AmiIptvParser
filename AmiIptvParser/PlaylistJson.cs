using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AmiIptvParser;

// JSON form of a processed playlist: the library produces and consumes
// it, the application decides where the file lives and when it is
// refreshed. Compact, versioned, and written with a source-generated
// serializer so no reflection is needed at runtime.
internal static class PlaylistJson
{
    private const int CurrentVersion = 1;

    public static string Serialize(M3uPlaylist playlist, DateTimeOffset? exportedAt)
    {
        return JsonSerializer.Serialize(ToDto(playlist, exportedAt), PlaylistJsonContext.Default.PlaylistDto);
    }

    public static async Task SerializeAsync(
        M3uPlaylist playlist,
        DateTimeOffset? exportedAt,
        Stream stream,
        CancellationToken cancellationToken)
    {
        await JsonSerializer.SerializeAsync(
            stream,
            ToDto(playlist, exportedAt),
            PlaylistJsonContext.Default.PlaylistDto,
            cancellationToken).ConfigureAwait(false);
    }

    public static (M3uPlaylist Playlist, DateTimeOffset? ExportedAt) Deserialize(string json)
    {
        PlaylistDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize(json, PlaylistJsonContext.Default.PlaylistDto);
        }
        catch (JsonException exception)
        {
            throw new PlaylistFormatException("The playlist JSON could not be read.", exception);
        }

        return FromDto(dto);
    }

    public static async Task<(M3uPlaylist Playlist, DateTimeOffset? ExportedAt)> DeserializeAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        PlaylistDto? dto;
        try
        {
            dto = await JsonSerializer.DeserializeAsync(
                stream,
                PlaylistJsonContext.Default.PlaylistDto,
                cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new PlaylistFormatException("The playlist JSON could not be read.", exception);
        }

        return FromDto(dto);
    }

    private static PlaylistDto ToDto(M3uPlaylist playlist, DateTimeOffset? exportedAt)
    {
        var entries = new List<PlaylistEntryDto>(playlist.Entries.Length);
        foreach (PlaylistEntry entry in playlist.Entries)
        {
            entries.Add(new PlaylistEntryDto
            {
                Number = entry.Number,
                Title = entry.Title,
                Url = entry.Url.OriginalString,
                TvgId = entry.TvgId,
                TvgName = entry.TvgName,
                LogoUrl = entry.LogoUrl,
                Group = entry.Group,
                DurationTicks = entry.Duration?.Ticks,
                Kind = (int)entry.Kind,
                Attributes = entry.Attributes.Count == 0
                    ? null
                    : entry.Attributes.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal),
            });
        }

        return new PlaylistDto
        {
            Version = CurrentVersion,
            ExportedAt = exportedAt,
            HeaderAttributes = playlist.HeaderAttributes.Count == 0
                ? null
                : playlist.HeaderAttributes.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal),
            Entries = entries,
        };
    }

    private static (M3uPlaylist Playlist, DateTimeOffset? ExportedAt) FromDto(PlaylistDto? dto)
    {
        if (dto is null)
        {
            throw new PlaylistFormatException("The playlist JSON is empty.");
        }

        if (dto.Version != CurrentVersion)
        {
            throw new PlaylistFormatException(
                $"Unsupported playlist JSON version {dto.Version}. This library reads version {CurrentVersion}.");
        }

        if (dto.Entries is null)
        {
            throw new PlaylistFormatException("The playlist JSON has no entries.");
        }

        var entries = ImmutableArray.CreateBuilder<PlaylistEntry>(dto.Entries.Count);
        foreach (PlaylistEntryDto? entry in dto.Entries)
        {
            if (entry is null)
            {
                throw new PlaylistFormatException("The playlist JSON holds an empty entry.");
            }

            entries.Add(FromDto(entry));
        }

        var playlist = new M3uPlaylist(
            entries.MoveToImmutable(),
            ToAttributes(dto.HeaderAttributes));
        return (playlist, dto.ExportedAt);
    }

    private static PlaylistEntry FromDto(PlaylistEntryDto dto)
    {
        if (dto.Title is null || string.IsNullOrWhiteSpace(dto.Url)
            || !Uri.TryCreate(dto.Url, UriKind.RelativeOrAbsolute, out Uri? url)
            || dto.Kind is < (int)ContentKind.Live or > (int)ContentKind.Episode)
        {
            throw new PlaylistFormatException($"Playlist JSON entry {dto.Number} is not usable.");
        }

        return new PlaylistEntry(
            dto.Number,
            dto.Title,
            url,
            dto.TvgId,
            dto.TvgName,
            dto.LogoUrl,
            dto.Group,
            dto.DurationTicks is { } ticks ? TimeSpan.FromTicks(ticks) : null,
            (ContentKind)dto.Kind,
            ToAttributes(dto.Attributes));
    }

    private static ImmutableDictionary<string, string> ToAttributes(
        Dictionary<string, string?>? attributes)
    {
        if (attributes is null || attributes.Count == 0)
        {
            return ImmutableDictionary<string, string>.Empty;
        }

        var builder = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        foreach ((string key, string? value) in attributes)
        {
            if (value is null)
            {
                throw new PlaylistFormatException(
                    $"The playlist JSON attribute '{key}' has no value.");
            }

            builder[key] = value;
        }

        return builder.ToImmutable();
    }
}

internal sealed class PlaylistDto
{
    public int Version { get; set; }

    public DateTimeOffset? ExportedAt { get; set; }

    public Dictionary<string, string?>? HeaderAttributes { get; set; }

    public List<PlaylistEntryDto>? Entries { get; set; }
}

internal sealed class PlaylistEntryDto
{
    public int Number { get; set; }

    public string? Title { get; set; }

    public string? Url { get; set; }

    public string? TvgId { get; set; }

    public string? TvgName { get; set; }

    public string? LogoUrl { get; set; }

    public string? Group { get; set; }

    public long? DurationTicks { get; set; }

    public int Kind { get; set; }

    public Dictionary<string, string?>? Attributes { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PlaylistDto))]
internal sealed partial class PlaylistJsonContext : JsonSerializerContext
{
}
