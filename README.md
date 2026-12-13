# AmiIptvParser

**English** | [Español](https://github.com/amian84/AmiIptvParser/blob/main/README.es.md)

[![CI](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml/badge.svg)](https://github.com/amian84/AmiIptvParser/actions/workflows/ci.yml)

Parse IPTV playlists in M3U and M3U8 format and query them as a processed catalog: repeated channels grouped into items with variants, separators and adult groups filtered, episodes grouped into series, and windowed queries for large playlists. The library targets `net10.0`; it exports the processed playlist as JSON for the application's local copy, but where that file lives and when it is refreshed belong to the application. The only NuGet dependency is `Microsoft.Extensions.Logging.Abstractions`. The logger arguments on `PlaylistClient` and `PlaylistLoader` are optional.

- Read a playlist from a string, a `TextReader`, a `Stream`, or a file, and get an immutable `M3uPlaylist`.
- Each `PlaylistEntry` exposes its number, title, URL, `tvg-id`, `tvg-name`, `tvg-logo`, group, duration, content kind, and every attribute of its `#EXTINF` line.
- Classify entries as live, movie, or episode with the default rules, or plug in your own classifier.
- Download a remote playlist with `PlaylistClient`, which uses the `HttpClient` you pass in.
- Load a `PlaylistCatalog` from a URL or from the JSON a catalog exported, and query it by kind, group, and search in windows (`Skip`/`Take`) instead of materializing the whole playlist.

License: [MIT](https://github.com/amian84/AmiIptvParser/blob/main/LICENSE).

## Contents

- [Install](#install)
- [Quick start](#quick-start)
- [Parsing playlists](#parsing-playlists)
- [The playlist and its entries](#the-playlist-and-its-entries)
- [Content kind classification](#content-kind-classification)
- [Downloading a playlist with PlaylistClient](#downloading-a-playlist-with-playlistclient)
- [Filtering and grouping entries](#filtering-and-grouping-entries)
- [The catalog: grouping, filtering, and windowed queries](#the-catalog-grouping-filtering-and-windowed-queries)
- [Errors](#errors)
- [Value equality](#value-equality)
- [Migrating from 0.0.x](#migrating-from-00x)
- [Building and testing from source](#building-and-testing-from-source)
- [License](#license)

## Install

```bash
dotnet add package AmiIptvParser
```

Requires the .NET 10 SDK. Package version `1.0.0` is published from the git tag `v1.0.0`. Until that tag is pushed, nuget.org only has `0.0.1` and `0.0.2`, which use a different API. See [docs/publishing.md](https://github.com/amian84/AmiIptvParser/blob/main/docs/publishing.md).

## Quick start

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));
foreach (var channel in playlist.Entries.Live())
{
    Console.WriteLine($"{channel.Number}. {channel.Title}");
}

using var http = new HttpClient();
var remote = await new PlaylistClient(http).LoadAsync(new Uri("https://example.com/playlist.m3u"));
```

`PlaylistClient` uses the `HttpClient` you pass in. Set timeouts and handlers on that client. A non-success HTTP status throws `HttpRequestException` and the body is not parsed.

`Movies()`, `Episodes()`, `Groups()`, and `InGroup("News")` filter the same list. An HLS `.m3u8` entry is `ContentKind.Live`. Xtream `/movie/` and `/series/` paths are movies and episodes. Titles keep commas that sit inside the name.

## Parsing playlists

`M3uParser` is a static class. There is no overload that takes a file path; open the file and pass its text, a `TextReader`, or a `Stream`.

### From a string

```csharp
using AmiIptvParser;

const string Text = """
    #EXTM3U
    #EXTINF:-1 tvg-id="news.one" group-title="News",News One
    http://example.test/news-one
    """;

M3uPlaylist playlist = M3uParser.Parse(Text);
Console.WriteLine(playlist.Entries.Length);
```

A leading byte-order mark (`U+FEFF`) in the string is ignored.

### From a TextReader

The caller owns and disposes the reader.

```csharp
using AmiIptvParser;

using var reader = new StreamReader("channels.m3u");
M3uPlaylist playlist = M3uParser.Parse(reader);
```

Like the string and stream overloads, `Parse(TextReader)` ignores a leading byte-order mark (`U+FEFF`) on the first line, so the header attributes on the `#EXTM3U` line are kept even when the reader does not strip the mark itself.

### From a stream or a file

The stream overloads read the bytes as UTF-8, detect a byte-order mark (UTF-8 and UTF-16), and do not dispose the stream.

```csharp
using AmiIptvParser;

var cancellationToken = CancellationToken.None; // or a token from your application

await using var stream = File.OpenRead("channels.m3u");
M3uPlaylist playlist = await M3uParser.ParseAsync(stream, cancellationToken);
```

### Streaming entries one by one

`ParseEntriesAsync` returns an `IAsyncEnumerable<PlaylistEntry>`, so a large playlist can be processed without keeping every entry in memory. It does not return the header attributes; use `ParseAsync` when you need them.

```csharp
using AmiIptvParser;

var cancellationToken = CancellationToken.None; // or a token from your application

await using var stream = File.OpenRead("channels.m3u");
await foreach (var entry in M3uParser.ParseEntriesAsync(stream, cancellationToken))
{
    Console.WriteLine($"{entry.Number}: {entry.Title}");
}
```

Every `Parse`, `ParseAsync`, and `ParseEntriesAsync` overload has a variant that takes an `IContentKindClassifier`. See [Content kind classification](#content-kind-classification).

### What the parser accepts and skips

- `#EXTM3U` and `#EXTINF` are matched without regard to case. LF and CRLF line endings both work.
- Entries whose `#EXTINF` line has no attributes are kept.
- The title is the text after the first comma that sits outside quotes, so commas inside quoted attributes or inside the title are kept.
- A URL line that has no preceding `#EXTINF` is skipped. An `#EXTINF` that is followed by another `#EXTINF`, or that has no URL before the end of the file, is dropped.
- Other directives, such as `#EXTVLCOPT`, are ignored. Attributes must be written as `key="value"` with double quotes; unquoted attributes are ignored.
- Entry URLs may be relative.
- Empty or whitespace-only input is an empty playlist.
- Input that has content but neither an `#EXTM3U` header nor any entry, such as an HTML error page, is not M3U and throws `PlaylistFormatException`. With `ParseEntriesAsync` the exception is thrown when the enumeration reaches the end of the input.

## The playlist and its entries

`M3uPlaylist` has two properties. They are set when the playlist is created and can be changed on a copy with a `with` expression (see [Value equality](#value-equality)):

| Property | Type | Description |
| --- | --- | --- |
| `Entries` | `ImmutableArray<PlaylistEntry>` | Entries in file order. |
| `HeaderAttributes` | `ImmutableDictionary<string, string>` | Attributes from the `#EXTM3U` line, such as `url-tvg`. Empty when the header has none. |

`PlaylistEntry` has these properties, also set at creation and changeable on a copy with `with`:

| Property | Type | Description |
| --- | --- | --- |
| `Number` | `int` | 1-based position in the playlist. |
| `Title` | `string` | Display title, the text after the first comma outside quotes. |
| `Url` | `Uri` | Stream or media URI. May be relative. |
| `TvgId` | `string?` | `tvg-id` attribute, or `null` when missing or blank. |
| `TvgName` | `string?` | `tvg-name` attribute, or `null` when missing or blank. |
| `LogoUrl` | `string?` | `tvg-logo` attribute, or `null` when missing or blank. |
| `Group` | `string?` | `group-title` attribute, or the `#EXTGRP` value that preceded the entry. `group-title` wins when both are present. |
| `Duration` | `TimeSpan?` | Duration declared on `#EXTINF`, in seconds. `null` when the duration is negative (the usual live marker, `-1`) or missing. |
| `Kind` | `ContentKind` | `Live`, `Movie`, or `Episode`, set by the active classifier. |
| `Attributes` | `ImmutableDictionary<string, string>` | Every `key="value"` attribute from the `#EXTINF` line. |

Attribute keys, in both `Attributes` and `HeaderAttributes`, are stored in lowercase; values are kept as written. Look keys up in lowercase. If a key appears more than once, the last value wins.

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse("""
    #EXTM3U url-tvg="http://example.test/epg.xml"
    #EXTINF:-1 TVG-ID="news.one" tvg-logo="http://example.test/news.png" GROUP-TITLE="News" catchup="append",News One
    http://example.test/news-one
    """);

if (playlist.HeaderAttributes.TryGetValue("url-tvg", out var epgUrl))
{
    Console.WriteLine($"EPG: {epgUrl}");
}

foreach (var entry in playlist.Entries)
{
    Console.WriteLine($"{entry.Number}. {entry.Title} [{entry.Group}] {entry.Kind}");
    Console.WriteLine($"  tvg-id: {entry.TvgId}, logo: {entry.LogoUrl}");

    // Other attributes are only in the dictionary, with lowercase keys.
    if (entry.Attributes.TryGetValue("catchup", out var catchup))
    {
        Console.WriteLine($"  catchup: {catchup}");
    }
}
```

`#EXTGRP` applies only to the next entry.

## Content kind classification

`ContentKind` has three values: `Live`, `Movie`, and `Episode`. When you do not pass a classifier, the parser uses `DefaultContentKindClassifier`, which checks the entry URL and title in this order:

1. A `series` path segment (query string ignored) is `Episode`.
2. A `movie` path segment is `Movie`.
3. An `.m3u8` extension is `Live`.
4. A video container extension (`.mkv`, `.avi`, `.mp4`, `.m4v`, `.mov`, `.wmv`, `.flv`, `.webm`, `.mpg`, `.mpeg`) is `Movie`, or `Episode` when the title contains an `SxxEyy` token such as `S01E02`.
5. Anything else, including `.ts`, is `Live`.

The extension check ignores case.

To use your own rules, implement `IContentKindClassifier` and pass it to the parser. `Classify` receives the entry before its kind is assigned, so its current `Kind` is `Live` and can be ignored.

```csharp
using AmiIptvParser;

var classifier = new RadioAwareClassifier();

// Text you already have.
var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"), classifier);
foreach (var entry in playlist.Entries)
{
    Console.WriteLine($"{entry.Title}: {entry.Kind}");
}

// A playlist you download.
using var http = new HttpClient();
var options = new PlaylistClientOptions(PlaylistClient.DefaultUserAgent) { Classifier = classifier };
var remote = await new PlaylistClient(http, options).LoadAsync(new Uri("https://example.com/playlist.m3u"));

public sealed class RadioAwareClassifier : IContentKindClassifier
{
    private readonly DefaultContentKindClassifier _default = new();

    public ContentKind Classify(PlaylistEntry entry)
    {
        // Providers mark radio stations with radio="true" on the #EXTINF line.
        if (entry.Attributes.TryGetValue("radio", out var radio) && radio == "true")
        {
            return ContentKind.Live;
        }

        return _default.Classify(entry);
    }
}
```

`PlaylistClient` uses `PlaylistClientOptions.Classifier` for every entry it parses. It defaults to `DefaultContentKindClassifier`. The value cannot be `null`.

## Downloading a playlist with PlaylistClient

`PlaylistClient` sends a GET request with the `HttpClient` you pass in and parses the response body as M3U. You own the `HttpClient` and dispose it; timeouts, proxies, and handlers belong to that client. `PlaylistClient` does not cache playlists on disk.

The request carries `Accept: */*` and a `User-Agent`. The default User-Agent is `PlaylistClient.DefaultUserAgent` (`AmiIptvParser/1.0`). Some Xtream servers reject requests without a User-Agent they recognize, so set your own with `PlaylistClientOptions` when needed. The same options object carries the `Classifier` described above. The constructor rejects a blank User-Agent or one that contains line breaks.

```csharp
using AmiIptvParser;

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
var options = new PlaylistClientOptions("VLC/3.0.20 LibVLC/3.0.20");
var client = new PlaylistClient(http, options);

using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
M3uPlaylist playlist = await client.LoadAsync(
    new Uri("https://example.com/get.php?type=m3u_plus"),
    cancellation.Token);

Console.WriteLine($"{playlist.Entries.Length} entries");
```

The playlist URL must be absolute.

The third constructor argument is an optional `ILogger<PlaylistClient>`. The client logs the host it loads from and the number of entries, never the full playlist URL, so credentials embedded in Xtream URLs do not reach the logs.

```csharp
using AmiIptvParser;
using Microsoft.Extensions.Logging;

// HttpClient and ILogger<PlaylistClient> can come from dependency injection.
public sealed class PlaylistLoader(HttpClient httpClient, ILogger<PlaylistClient> logger)
{
    private readonly PlaylistClient _client = new(httpClient, logger: logger);

    public Task<M3uPlaylist> LoadAsync(Uri url, CancellationToken cancellationToken = default)
        => _client.LoadAsync(url, cancellationToken);
}
```

## Filtering and grouping entries

`PlaylistEntryExtensions` adds extension methods on any `IEnumerable<PlaylistEntry>`, including `playlist.Entries`. They keep the original order and are evaluated lazily.

| Method | Returns |
| --- | --- |
| `Live()` | Entries whose `Kind` is `ContentKind.Live`. |
| `Movies()` | Entries whose `Kind` is `ContentKind.Movie`. |
| `Episodes()` | Entries whose `Kind` is `ContentKind.Episode`. |
| `Groups()` | Distinct, non-blank group names, in first-seen order. |
| `InGroup(group)` | Entries whose `Group` equals `group`. The comparison is ordinal and case-sensitive. `group` must not be blank. |

```csharp
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));

Console.WriteLine($"Live: {playlist.Entries.Live().Count()}");
Console.WriteLine($"Movies: {playlist.Entries.Movies().Count()}");
Console.WriteLine($"Episodes: {playlist.Entries.Episodes().Count()}");

foreach (var group in playlist.Entries.Groups())
{
    var count = playlist.Entries.InGroup(group).Count();
    Console.WriteLine($"{group}: {count}");
}

foreach (var movie in playlist.Entries.Movies().InGroup("Movies"))
{
    Console.WriteLine(movie.Title);
}
```

## The catalog: grouping, filtering, and windowed queries

`PlaylistCatalog` is the processed playlist every application shares: it groups repeated channels into one item with variants ("La 1 HD 1080", "La 1 HD", and "La 1 SD" are one item), hides separator entries and, when asked, adult-content groups, groups episodes into series with seasons, and answers windowed queries so the application only creates its own row objects for the items on screen instead of one per entry of a playlist that may hold hundreds of thousands.

`PlaylistLoader` loads the catalog. The application decides when to refresh: it calls the URL overload to download and parse, or the JSON overload to enter with its local copy. The catalog exports that copy as JSON (`ExportJson`); where the file lives is the application's business. The export carries the load stamp (`LoadedAt`), so the application can tell whether its copy is stale.

```csharp
using AmiIptvParser;

using var http = new HttpClient();
var loader = new PlaylistLoader(http);
var options = new PlaylistCatalogOptions { HideAdultContent = true };

// Refresh: download and parse. Then store the local copy.
PlaylistCatalog catalog = await loader.LoadAsync(new Uri("https://example.com/playlist.m3u"), options);
await File.WriteAllTextAsync("playlist-cache.json", catalog.ExportJson());

// Next start: enter with the local copy, without parsing M3U again.
catalog = await PlaylistLoader.LoadJsonFileAsync("playlist-cache.json", options);

foreach (var group in catalog.Groups(ContentKind.Live))
{
    Console.WriteLine(group);
}

// One window of a group, as the user scrolls: 40 items at a time.
PlaylistPage page = catalog.Query(new PlaylistQuery
{
    Kind = ContentKind.Live,
    Group = "Spain",
    SearchText = "la 1",
    Skip = 0,
    Take = 40,
});
Console.WriteLine($"{page.Items.Length} of {page.TotalCount}");
foreach (PlaylistItem item in page.Items)
{
    Console.WriteLine(item.Entry.Title);
    if (item.HasVariants)
    {
        Console.WriteLine(string.Join(", ", item.VariantLabels));
    }
}

// Series, grouped from the episodes and sorted by title.
SeriesPage series = catalog.QuerySeries(new SeriesQuery { Take = 40 });
foreach (SeriesItem show in series.Items)
{
    Console.WriteLine($"{show.Title}: {show.EpisodeCount} episodes");
}
```

The display configuration lives in the application settings and reaches the catalog as `PlaylistCatalogOptions`: `GroupRepeatedChannels` (default true), `HideSeparators` (default true), and `HideAdultContent` (default false). `HideAdultContent` looks at the group name only: entries in an adult group (for example `XXX` or `Adultos`) are hidden, but an entry whose title looks adult inside a non-adult group stays visible. Series are grouped within their group, as channels are: the same series in two groups stays as two items. Filtering runs before grouping, so a search or an application predicate (`PlaylistQuery.Filter`, for example "is a favourite") that matches any variant surfaces the item, represented by its first matching variant, and the item carries only the variants that matched the filter (searching "SD" returns the channel with only its SD variant). `PlaylistQuery.SortOrder` keeps playlist order by default and can sort by title, ignoring case and accents.

The grouping rules are also public on their own: `ChannelGrouping.GroupKey` and `ChannelGrouping.VariantLabels`, `ChannelSeparators.IsSeparator`, `AdultContentFilter.IsAdultGroup`, and `SeriesGrouping.BaseTitle`, `SeasonNumber`, and `EpisodeNumber`.

## Errors

| Exception | When |
| --- | --- |
| `PlaylistFormatException` | The exported JSON given to `PlaylistLoader.FromJson`, `LoadJsonAsync`, or `LoadJsonFileAsync` is not readable, has an unsupported version, or holds an unusable entry. Also when the input has content but neither an `#EXTM3U` header nor any entry (an HTML error page, for example), an entry URL cannot be parsed as a URI, or a duration does not fit in `TimeSpan`. The messages for an unusable URI and for a too-large duration give the entry number. |
| `HttpRequestException` | `PlaylistClient.LoadAsync` received a non-success HTTP status. The body is not parsed. `StatusCode` holds the status. |
| `OperationCanceledException` | The cancellation token was canceled during a parse or a download. |
| `ArgumentNullException` | A required argument such as the content, reader, stream, classifier, `HttpClient`, or URL is `null`, or a `with` or initializer sets `Title`, `Url`, `Attributes`, `HeaderAttributes`, `UserAgent`, or `Classifier` to `null`. |
| `ArgumentOutOfRangeException` | A catalog query received a negative `Skip`, a non-positive `Take`, an unknown `ContentKind`, or an unknown `PlaylistSortOrder`. |
| `ArgumentException` | `PlaylistClient.LoadAsync` received a relative URL, the User-Agent is blank or contains line breaks, `InGroup` received a blank group, or a `with` or initializer sets `M3uPlaylist.Entries` to a default array. |

The parser is lenient with incomplete playlists: dangling `#EXTINF` lines and URL lines without `#EXTINF` are skipped instead of throwing, and empty or whitespace-only input is an empty playlist. Text that is not M3U at all, such as an HTML error page, throws `PlaylistFormatException`, whether it comes from `M3uParser` or from a `200 OK` response to `PlaylistClient.LoadAsync`.

```csharp
using AmiIptvParser;

using var http = new HttpClient();
var client = new PlaylistClient(http);

try
{
    var playlist = await client.LoadAsync(new Uri("https://example.com/playlist.m3u"));
    Console.WriteLine($"{playlist.Entries.Length} entries");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Download failed: {(int?)ex.StatusCode} {ex.Message}");
}
catch (PlaylistFormatException ex)
{
    Console.WriteLine($"Invalid playlist: {ex.Message}");
}
```

## Value equality

`M3uPlaylist`, `PlaylistEntry`, and `PlaylistClientOptions` are records. Their properties are init-only, so you can build a changed copy with a `with` expression. `M3uPlaylist` and `PlaylistEntry` compare their collections by content: two playlists parsed from the same text are equal and have the same hash code, even though their entry arrays and attribute dictionaries are different instances. The order of attributes inside a dictionary does not matter. Entries are compared in order, so two playlists with the same entries in a different order are not equal.

```csharp
using AmiIptvParser;

var first = M3uParser.Parse(File.ReadAllText("channels.m3u"));
var second = M3uParser.Parse(File.ReadAllText("channels-copy.m3u"));

if (first == second)
{
    Console.WriteLine("The playlists have the same content.");
}
```

Properties that are not nullable keep their guarantees on a copy: setting `Title`, `Url`, or `Attributes` to `null`, or `M3uPlaylist.Entries` to a default array, throws. The nullable ones (`TvgId`, `TvgName`, `LogoUrl`, `Group`, `Duration`) can be set to `null`.

```csharp
using System.Collections.Immutable;
using AmiIptvParser;

var playlist = M3uParser.Parse(File.ReadAllText("channels.m3u"));

// Rename the first entry and drop its group, without touching the original.
var entry = playlist.Entries[0] with { Title = "Renamed", Group = null };

// Swap one entry in a copy of the playlist.
var edited = playlist with { Entries = playlist.Entries.SetItem(0, entry) };

Console.WriteLine(edited == playlist); // False
```

## Migrating from 0.0.x

1.0 is a new API. `AmiParser`, the disk cache, and the PlaylistsNET dependency are gone. There is no compatibility shim. Details are in [CHANGELOG.md](https://github.com/amian84/AmiIptvParser/blob/main/CHANGELOG.md).

- Replace `AmiParser.ProcessListSync` and `AmiParser.ProcessListAsync` with `M3uParser` for text you already have, or with `PlaylistClient` when the playlist has to be downloaded.
- The static facade kept a process-wide playlist. In 1.0 you keep the `M3uPlaylist` that the parser or the client returns.
- Watch history, resume positions, and a disk cache, if you still want them, belong in your application.
- Invalid playlist text throws `PlaylistFormatException`. The integer error codes (`5001`, `5002`, `5005`, `580`) are gone.
- The target framework is `net10.0` only, and the license is MIT.

## Building and testing from source

```bash
git clone https://github.com/amian84/AmiIptvParser.git
cd AmiIptvParser
dotnet build AmiIptvParser.slnx -c Release
dotnet test AmiIptvParser.slnx -c Release
dotnet pack AmiIptvParser/AmiIptvParser.csproj -c Release -o artifacts
```

The tests use embedded playlist fixtures and a fake HTTP handler, so they do not need network access. The package version comes from git tags; see [docs/publishing.md](https://github.com/amian84/AmiIptvParser/blob/main/docs/publishing.md).

## License

[MIT](https://github.com/amian84/AmiIptvParser/blob/main/LICENSE) © 2022-2026 David Amian.
