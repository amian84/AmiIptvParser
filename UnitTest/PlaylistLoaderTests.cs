using System.Collections.Immutable;
using System.Net;
using System.Text;

using AmiIptvParser;

using AwesomeAssertions;

using Microsoft.Extensions.Logging;

using NSubstitute;

using Xunit;

namespace UnitTest;

public sealed class PlaylistLoaderTests
{
    private const string PlaylistBody = """
        #EXTM3U x-tvg-url="http://example.test/guide.xml"
        #EXTINF:-1 tvg-id="la1.es" tvg-logo="http://example.test/la1.png" group-title="Spain",La 1 HD 1080
        http://example.test/live/la1
        #EXTINF:-1 tvg-id="la1.es" group-title="Spain",La 1 SD
        http://example.test/live/la1sd
        #EXTINF:5400 group-title="Movies",A Film (2024)
        http://example.test/movie/film.mp4
        """;

    private static readonly DateTimeOffset LoadedAt = new(2026, 12, 13, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Should_RoundTripUrlToJsonToCatalog_When_ExportingAndReloading()
    {
        using var provider = TestClients.CreateProvider(new StubHandler(PlaylistBody));
        var loader = new PlaylistLoader(
            TestClients.CreateHttpClient(provider),
            timeProvider: new FixedTimeProvider(LoadedAt));

        PlaylistCatalog downloaded = await loader.LoadAsync(
            new Uri("http://example.test/list.m3u"),
            cancellationToken: TestContext.Current.CancellationToken);
        string json = downloaded.ExportJson();
        PlaylistCatalog reloaded = PlaylistLoader.FromJson(json);

        downloaded.LoadedAt.Should().Be(LoadedAt);
        reloaded.LoadedAt.Should().Be(LoadedAt);
        reloaded.Playlist.Should().Be(downloaded.Playlist);
        reloaded.Query(new PlaylistQuery { Group = "Spain" }).TotalCount.Should().Be(1);
        reloaded.Query(new PlaylistQuery { Kind = ContentKind.Movie }).TotalCount.Should().Be(1);
    }

    [Fact]
    public async Task Should_LogOnlyTheHost_When_LoadingFromUrlWithCredentials()
    {
        var logger = Substitute.For<ILogger<PlaylistLoader>>();
        logger.IsEnabled(LogLevel.Debug).Returns(true);
        using var provider = TestClients.CreateProvider(new StubHandler(PlaylistBody));
        var loader = new PlaylistLoader(TestClients.CreateHttpClient(provider), logger: logger);

        await loader.LoadAsync(
            new Uri("http://user:secret@example.test/list.m3u"),
            cancellationToken: TestContext.Current.CancellationToken);

        string[] messages = [.. logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(call => call.GetArguments()[2]?.ToString() ?? string.Empty)];
        messages.Should().Contain(message =>
            message.Contains("example.test", StringComparison.Ordinal));
        messages.Should().OnlyContain(message =>
            !message.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Should_LoadLocalCopyFromJsonFile_When_PathIsGiven()
    {
        PlaylistCatalog catalog = PlaylistCatalogTests.Catalog(
            PlaylistCatalogTests.Live("La 1 HD", "Spain"));
        string path = Path.Combine(Path.GetTempPath(), $"ami-iptv-{Guid.NewGuid():N}.json");
        try
        {
            await File.WriteAllTextAsync(path, catalog.ExportJson(), TestContext.Current.CancellationToken);

            PlaylistCatalog loaded = await PlaylistLoader.LoadJsonFileAsync(
                path,
                cancellationToken: TestContext.Current.CancellationToken);

            loaded.EntryCount.Should().Be(1);
            loaded.Query(new PlaylistQuery()).Items[0].Entry.Title.Should().Be("La 1 HD");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Should_LoadLocalCopyFromJsonStream_When_StreamIsGiven()
    {
        PlaylistCatalog catalog = PlaylistCatalogTests.Catalog(
            PlaylistCatalogTests.Live("La 1 HD", "Spain"));
        using var stream = new MemoryStream();
        await catalog.ExportJsonAsync(stream, TestContext.Current.CancellationToken);
        stream.Position = 0;

        PlaylistCatalog loaded = await PlaylistLoader.LoadJsonAsync(
            stream,
            cancellationToken: TestContext.Current.CancellationToken);

        loaded.Playlist.Should().Be(catalog.Playlist);
    }

    [Fact]
    public void Should_PreserveEntryData_When_RoundTrippingJson()
    {
        var entry = new PlaylistEntry(
            7,
            "La 1 HD",
            new Uri("relative/stream", UriKind.Relative),
            tvgId: "la1.es",
            tvgName: "La 1",
            logoUrl: "http://example.test/la1.png",
            group: "Spain",
            duration: TimeSpan.FromMinutes(90),
            kind: ContentKind.Movie,
            attributes: ImmutableDictionary<string, string>.Empty.Add("tvg-id", "la1.es"));
        var catalog = new PlaylistCatalog(
            new M3uPlaylist([entry], ImmutableDictionary<string, string>.Empty.Add("x-tvg-url", "http://example.test/guide.xml")),
            loadedAt: LoadedAt);

        PlaylistCatalog reloaded = PlaylistLoader.FromJson(catalog.ExportJson());

        reloaded.Playlist.Entries[0].Should().Be(entry);
        reloaded.Playlist.HeaderAttributes["x-tvg-url"].Should().Be("http://example.test/guide.xml");
    }

    [Fact]
    public void Should_Throw_When_JsonIsNotAPlaylist()
    {
        Action act = () => PlaylistLoader.FromJson("{not json");

        act.Should().Throw<PlaylistFormatException>();
    }

    [Fact]
    public void Should_Throw_When_JsonVersionIsUnsupported()
    {
        Action act = () => PlaylistLoader.FromJson("""{"version":99,"entries":[]}""");

        act.Should().Throw<PlaylistFormatException>().WithMessage("*99*");
    }

    [Theory]
    [InlineData("""{"version":1,"entries":[null]}""")]
    [InlineData("""{"version":1,"entries":[{"number":1,"title":"La 1","url":"","kind":0}]}""")]
    [InlineData("""{"version":1,"headerAttributes":{"x-tvg-url":null},"entries":[]}""")]
    public void Should_Throw_When_JsonEntryIsNotUsable(string json)
    {
        Action act = () => PlaylistLoader.FromJson(json);

        act.Should().Throw<PlaylistFormatException>();
    }

    private sealed class StubHandler(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8),
            });
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
