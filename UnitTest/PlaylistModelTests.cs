using System.Collections.Immutable;

using AmiIptvParser;

using AwesomeAssertions;

using Xunit;

namespace UnitTest;

public sealed class PlaylistModelTests
{
    [Fact]
    public void Should_CompareEntriesByContent_When_AttributeOrderDiffers()
    {
        var left = Build(ImmutableDictionary.CreateRange(
        [
            Key("tvg-id", "n"),
            Key("group-title", "News"),
        ]));
        var right = Build(ImmutableDictionary.CreateRange(
        [
            Key("group-title", "News"),
            Key("tvg-id", "n"),
        ]));

        ReferenceEquals(left.Attributes, right.Attributes).Should().BeFalse();
        left.Should().Be(right);
        left.GetHashCode().Should().Be(right.GetHashCode());
    }

    [Fact]
    public void Should_RejectEntry_When_AttributeValueDiffers()
    {
        var left = Build(ImmutableDictionary.CreateRange([Key("tvg-id", "n")]));
        var right = Build(ImmutableDictionary.CreateRange([Key("tvg-id", "other")]));

        left.Should().NotBe(right);
    }

    [Fact]
    public void Should_ComparePlaylistsByContent_When_EntryCopiesDiffer()
    {
        var leftEntry = Build(ImmutableDictionary<string, string>.Empty);
        var rightEntry = Build(ImmutableDictionary<string, string>.Empty);
        var headerLeft = ImmutableDictionary.CreateRange([Key("refresh", "3600")]);
        var headerRight = ImmutableDictionary.CreateRange([Key("refresh", "3600")]);
        var left = new M3uPlaylist(ImmutableArray.Create(leftEntry), headerLeft);
        var right = new M3uPlaylist(ImmutableArray.Create(rightEntry), headerRight);

        left.Should().Be(right);
        left.GetHashCode().Should().Be(right.GetHashCode());
    }

    [Fact]
    public void Should_UseEmptyAttributes_When_CallerOmitsThem()
    {
        var entry = new PlaylistEntry(1, "News", new Uri("http://example.test/1"));

        entry.Attributes.Should().BeEmpty();
    }

    [Fact]
    public void Should_Throw_When_EntryTitleIsNull()
    {
        var act = () => new PlaylistEntry(1, null!, new Uri("http://example.test/1"));

        act.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("title");
    }

    [Fact]
    public void Should_Throw_When_EntryUrlIsNull()
    {
        var act = () => new PlaylistEntry(1, "News", null!);

        act.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("url");
    }

    [Fact]
    public void Should_Throw_When_PlaylistEntriesAreDefault()
    {
        var act = () => new M3uPlaylist(default, ImmutableDictionary<string, string>.Empty);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("entries");
    }

    [Fact]
    public void Should_Throw_When_HeaderAttributesAreNull()
    {
        var act = () => new M3uPlaylist(ImmutableArray<PlaylistEntry>.Empty, null!);

        act.Should().Throw<ArgumentNullException>().Which.ParamName.Should().Be("headerAttributes");
    }

    [Fact]
    public void Should_CopyEntryWithChange_When_WithExpressionIsUsed()
    {
        var original = new PlaylistEntry(
            3,
            "News",
            new Uri("http://example.test/news"),
            tvgId: "n",
            group: "News",
            duration: TimeSpan.FromSeconds(30),
            kind: ContentKind.Movie,
            attributes: ImmutableDictionary.CreateRange([Key("tvg-id", "n")]));

        var renamed = original with { Title = "Renamed" };

        renamed.Title.Should().Be("Renamed");
        original.Title.Should().Be("News");
        renamed.Number.Should().Be(3);
        renamed.Url.Should().Be(original.Url);
        renamed.TvgId.Should().Be("n");
        renamed.Group.Should().Be("News");
        renamed.Duration.Should().Be(TimeSpan.FromSeconds(30));
        renamed.Kind.Should().Be(ContentKind.Movie);
        renamed.Attributes.Should().BeSameAs(original.Attributes);
        renamed.Should().NotBe(original);
    }

    [Fact]
    public void Should_BeEqual_When_WithExpressionChangesNothing()
    {
        var original = M3uParser.Parse("""
            #EXTM3U
            #EXTINF:-1 tvg-id="n" group-title="News",News
            http://example.test/news
            """).Entries[0];

        var copy = original with { };
        var sameTitle = original with { Title = "News" };

        copy.Should().Be(original);
        sameTitle.Should().Be(original);
        sameTitle.GetHashCode().Should().Be(original.GetHashCode());
    }

    [Fact]
    public void Should_ClearNullableProperty_When_WithExpressionSetsNull()
    {
        var original = new PlaylistEntry(1, "News", new Uri("http://example.test/1"), group: "News");

        var cleared = original with { Group = null };

        cleared.Group.Should().BeNull();
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsTitleToNull()
    {
        var entry = Build(ImmutableDictionary<string, string>.Empty);

        var act = () => entry with { Title = null! };

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsUrlToNull()
    {
        var entry = Build(ImmutableDictionary<string, string>.Empty);

        var act = () => entry with { Url = null! };

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsAttributesToNull()
    {
        var entry = Build(ImmutableDictionary<string, string>.Empty);

        var act = () => entry with { Attributes = null! };

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Should_CopyPlaylistWithChange_When_WithExpressionIsUsed()
    {
        var entry = Build(ImmutableDictionary<string, string>.Empty);
        var original = new M3uPlaylist(ImmutableArray.Create(entry), ImmutableDictionary<string, string>.Empty);
        var header = ImmutableDictionary.CreateRange([Key("refresh", "3600")]);

        var changed = original with { HeaderAttributes = header };
        var emptied = original with { Entries = ImmutableArray<PlaylistEntry>.Empty };

        changed.HeaderAttributes.Should().BeSameAs(header);
        changed.Entries.Should().Equal(entry);
        changed.Should().NotBe(original);
        emptied.Entries.Should().BeEmpty();
        (original with { }).Should().Be(original);
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsPlaylistEntriesToDefault()
    {
        var playlist = new M3uPlaylist(ImmutableArray<PlaylistEntry>.Empty, ImmutableDictionary<string, string>.Empty);

        var act = () => playlist with { Entries = default };

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsHeaderAttributesToNull()
    {
        var playlist = new M3uPlaylist(ImmutableArray<PlaylistEntry>.Empty, ImmutableDictionary<string, string>.Empty);

        var act = () => playlist with { HeaderAttributes = null! };

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Should_CopyOptionsWithChange_When_WithExpressionIsUsed()
    {
        var options = new PlaylistClientOptions("Player/1");

        var changed = options with { UserAgent = "Player/2" };

        changed.UserAgent.Should().Be("Player/2");
        changed.Classifier.Should().BeSameAs(options.Classifier);
        options.UserAgent.Should().Be("Player/1");
        (options with { }).Should().Be(options);
    }

    [Fact]
    public void Should_Throw_When_WithExpressionSetsOptionsToNull()
    {
        var options = new PlaylistClientOptions("Player/1");

        var userAgent = () => options with { UserAgent = null! };
        var classifier = () => options with { Classifier = null! };

        userAgent.Should().Throw<ArgumentNullException>();
        classifier.Should().Throw<ArgumentNullException>();
    }

    private static PlaylistEntry Build(ImmutableDictionary<string, string> attributes)
        => new(1, "News", new Uri("http://example.test/1"), attributes: attributes);

    private static KeyValuePair<string, string> Key(string key, string value)
        => new(key, value);
}
