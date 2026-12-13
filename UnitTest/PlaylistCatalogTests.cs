using System.Collections.Immutable;
using System.Diagnostics;

using AmiIptvParser;

using AwesomeAssertions;

using Xunit;

namespace UnitTest;

public sealed class PlaylistCatalogTests
{
    [Fact]
    public void Should_GroupVariantsIntoOneItem_When_GroupingIsOn()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD 1080", "Spain"),
            Live("La 1 HD", "Spain"),
            Live("La 1 SD", "Spain"),
            Live("La 2 HD", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery { Group = "Spain" });

        page.TotalCount.Should().Be(2);
        page.Items[0].Entry.Title.Should().Be("La 1 HD 1080");
        page.Items[0].Variants.Select(variant => variant.Title)
            .Should().Equal("La 1 HD 1080", "La 1 HD", "La 1 SD");
        page.Items[0].HasVariants.Should().BeTrue();
        page.Items[1].HasVariants.Should().BeFalse();
    }

    [Fact]
    public void Should_KeepEveryVariantSeparate_When_GroupingIsOff()
    {
        PlaylistCatalog catalog = Catalog(
            new PlaylistCatalogOptions { GroupRepeatedChannels = false },
            Live("La 1 HD 1080", "Spain"),
            Live("La 1 HD", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery());

        page.TotalCount.Should().Be(2);
        page.Items.Should().OnlyContain(item => item.Variants.Length == 1);
    }

    [Fact]
    public void Should_NotMergeSameChannelAcrossGroups_When_GroupingIsOn()
    {
        PlaylistCatalog catalog = Catalog(
            Live("AXN HD", "Spain"),
            Live("AXN HD", "Spain"),
            Live("AXN HD", "Regional"));

        PlaylistPage page = catalog.Query(new PlaylistQuery());

        page.TotalCount.Should().Be(2);
        page.Items[0].Variants.Should().HaveCount(2);
        page.Items[0].VariantLabels.Should().Equal("AXN HD (Spain) (1)", "AXN HD (Spain) (2)");
        page.Items[1].Entry.Group.Should().Be("Regional");
    }

    [Fact]
    public void Should_HideSeparators_When_OptionIsOn()
    {
        PlaylistCatalog catalog = Catalog(
            Live("#1 ########## Spain", "Spain"),
            Live("#0 ES", "Spain"),
            Live("=========== LATAM", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery());

        page.Items.Select(item => item.Entry.Title).Should().Equal("#0 ES");
    }

    [Fact]
    public void Should_ShowSeparators_When_OptionIsOff()
    {
        PlaylistCatalog catalog = Catalog(
            new PlaylistCatalogOptions { HideSeparators = false },
            Live("#1 ########## Spain", "Spain"),
            Live("#0 ES", "Spain"));

        catalog.Query(new PlaylistQuery()).TotalCount.Should().Be(2);
    }

    [Fact]
    public void Should_HideAdultGroups_When_OptionIsOn()
    {
        PlaylistCatalog catalog = Catalog(
            new PlaylistCatalogOptions { HideAdultContent = true },
            Live("Canal Uno", "CINE PELÍCULAS XXX"),
            Live("Canal Dos", "SEXTO"),
            Live("Canal Tres", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery());

        page.Items.Select(item => item.Entry.Title).Should().Equal("Canal Dos", "Canal Tres");
        catalog.Groups().Should().Equal("SEXTO", "Spain");
    }

    [Fact]
    public void Should_ShowAdultGroups_When_OptionIsOff()
    {
        PlaylistCatalog catalog = Catalog(
            Live("Canal Uno", "Adultos"),
            Live("Canal Dos", "Spain"));

        catalog.Query(new PlaylistQuery()).TotalCount.Should().Be(2);
        catalog.Groups().Should().Equal("Adultos", "Spain");
    }

    [Fact]
    public void Should_ReturnWindowAndTotal_When_Paging()
    {
        PlaylistCatalog catalog = Catalog(
            [.. Enumerable.Range(1, 100).Select(number => Live($"Channel {number}", "Spain"))]);

        PlaylistPage first = catalog.Query(new PlaylistQuery { Skip = 0, Take = 40 });
        PlaylistPage second = catalog.Query(new PlaylistQuery { Skip = 40, Take = 40 });
        PlaylistPage last = catalog.Query(new PlaylistQuery { Skip = 80, Take = 40 });

        first.Items.Should().HaveCount(40);
        first.TotalCount.Should().Be(100);
        first.HasMore.Should().BeTrue();
        second.Items[0].Entry.Title.Should().Be("Channel 41");
        last.Items.Should().HaveCount(20);
        last.HasMore.Should().BeFalse();
    }

    [Fact]
    public void Should_SearchInsideSelectedGroup_When_SearchTextIsSet()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD", "Spain"),
            Live("La 2 HD", "Spain"),
            Live("La 1 HD", "Regional"));

        PlaylistPage page = catalog.Query(new PlaylistQuery { Group = "Spain", SearchText = "la 1" });

        page.TotalCount.Should().Be(1);
        page.Items[0].Entry.Group.Should().Be("Spain");
    }

    [Fact]
    public void Should_SurfaceItem_When_SearchMatchesOnlyOneVariant()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD 1080", "Spain"),
            Live("La 1 SD", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery { SearchText = "SD" });

        page.TotalCount.Should().Be(1);
        page.Items[0].Entry.Title.Should().Be("La 1 SD");
        page.Items[0].Variants.Select(variant => variant.Title).Should().Equal("La 1 SD");
        page.Items[0].HasVariants.Should().BeFalse();
    }

    [Fact]
    public void Should_ApplyApplicationFilter_When_FilterIsSet()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD", "Spain"),
            Live("La 2 HD", "Spain"));

        PlaylistPage page = catalog.Query(new PlaylistQuery
        {
            Filter = entry => entry.Title.StartsWith("La 2", StringComparison.Ordinal),
        });

        page.Items.Select(item => item.Entry.Title).Should().Equal("La 2 HD");
    }

    [Fact]
    public void Should_SortMoviesByTitle_When_TitleOrderIsRequested()
    {
        PlaylistCatalog catalog = Catalog(
            Movie("Álamo", "Movies"),
            Movie("zorro", "Movies"),
            Movie("Barco", "Movies"));

        PlaylistPage page = catalog.Query(new PlaylistQuery
        {
            Kind = ContentKind.Movie,
            SortOrder = PlaylistSortOrder.Title,
        });

        page.Items.Select(item => item.Entry.Title).Should().Equal("Álamo", "Barco", "zorro");
    }

    [Fact]
    public void Should_ListGroupsPerKind_When_KindIsGiven()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD", "Spain"),
            Movie("Film", "Movies"),
            Episode("Show S01E01", "Series"));

        catalog.Groups().Should().Equal("Spain", "Movies", "Series");
        catalog.Groups(ContentKind.Movie).Should().Equal("Movies");
        catalog.EntryCount.Should().Be(3);
    }

    [Fact]
    public void Should_GroupEpisodesIntoSeries_When_QueryingSeries()
    {
        PlaylistCatalog catalog = Catalog(
            Episode("Show (2024) S01E02", "Series"),
            Episode("Show (2024) S01E01", "Series"),
            Episode("Show (2024) S02E01", "Series"),
            Episode("Other T1 E1", "Series"),
            Episode("Loose E1", "Series"));

        SeriesPage page = catalog.QuerySeries(new SeriesQuery());

        page.TotalCount.Should().Be(3);
        SeriesItem show = page.Items.Single(series => series.Title == "Show");
        show.EpisodeCount.Should().Be(3);
        show.Seasons.Select(season => season.Number).Should().Equal(1, 2);
        show.Seasons[0].Episodes.Select(episode => episode.Title)
            .Should().Equal("Show (2024) S01E01", "Show (2024) S01E02");
        page.Items.Select(series => series.Title).Should().Equal("Loose", "Other", "Show");
    }

    [Fact]
    public void Should_NotMergeSameSeriesAcrossGroups_When_QueryingSeries()
    {
        PlaylistCatalog catalog = Catalog(
            Episode("Show S01E01", "Series ES"),
            Episode("Show S01E02", "Series ES"),
            Episode("Show S01E01", "Series EN"));

        SeriesPage page = catalog.QuerySeries(new SeriesQuery());

        page.TotalCount.Should().Be(2);
        page.Items.Single(series => series.Groups.Contains("Series ES"))
            .EpisodeCount.Should().Be(2);
        catalog.QuerySeries(new SeriesQuery { Group = "Series EN" })
            .Items.Single().EpisodeCount.Should().Be(1);
    }

    [Fact]
    public void Should_FilterSeriesByGroupAndSearch_When_QueryingSeries()
    {
        PlaylistCatalog catalog = Catalog(
            Episode("Alpha S01E01", "Series ES"),
            Episode("Beta S01E01", "Series EN"));

        SeriesPage page = catalog.QuerySeries(new SeriesQuery { Group = "Series EN", SearchText = "bet" });

        page.Items.Select(series => series.Title).Should().Equal("Beta");
        catalog.SeriesGroups().Should().Equal("Series ES", "Series EN");
    }

    [Fact]
    public void Should_MaterializeOnlyTheWindow_When_PlaylistIsHuge()
    {
        const int entryCount = 200_000;
        var entries = new PlaylistEntry[entryCount];
        for (int i = 0; i < entryCount; i++)
        {
            entries[i] = new PlaylistEntry(
                i + 1,
                $"Channel {i} HD",
                new Uri($"http://example.test/{i}"),
                group: $"Group {i % 100}");
        }

        var catalog = new PlaylistCatalog(new M3uPlaylist([.. entries], ImmutableDictionary<string, string>.Empty));

        // Warm the lazy grouping index, then measure one windowed query.
        catalog.Query(new PlaylistQuery { Group = "Group 7", Take = 40 });
        long before = GC.GetAllocatedBytesForCurrentThread();
        PlaylistPage page = catalog.Query(new PlaylistQuery { Group = "Group 7", Skip = 40, Take = 40 });
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        page.Items.Should().HaveCount(40);
        page.TotalCount.Should().Be(entryCount / 100);
        allocated.Should().BeLessThan(1_000_000);
    }

    [Fact]
    public void Should_Throw_When_WindowIsInvalid()
    {
        PlaylistCatalog catalog = Catalog(Live("La 1 HD", "Spain"));

        Action skip = () => catalog.Query(new PlaylistQuery { Skip = -1 });
        Action take = () => catalog.Query(new PlaylistQuery { Take = 0 });

        skip.Should().Throw<ArgumentOutOfRangeException>();
        take.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Should_Throw_When_SortOrderIsUnknown()
    {
        PlaylistCatalog catalog = Catalog(Live("La 1 HD", "Spain"));

        Action act = () => catalog.Query(new PlaylistQuery { SortOrder = (PlaylistSortOrder)99 });

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Should_Throw_When_EntryKindIsUnknown()
    {
        var entry = new PlaylistEntry(
            1,
            "La 1 HD",
            new Uri("http://example.test/live"),
            kind: (ContentKind)99);

        Action act = () => Catalog(entry);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Should_ReturnEveryItem_When_TakeIsHuge()
    {
        PlaylistCatalog catalog = Catalog(
            Live("La 1 HD", "Spain"),
            Episode("Show S01E01", "Series"));

        catalog.Query(new PlaylistQuery { Take = int.MaxValue }).Items.Should().HaveCount(1);
        catalog.QuerySeries(new SeriesQuery { Take = int.MaxValue }).Items.Should().HaveCount(1);
    }

    [Fact]
    public void Should_DropCachedGroupKeys_When_TtlExpiresWithoutGroupedQueries()
    {
        var catalog = new PlaylistCatalog(
            new M3uPlaylist(
                [Live("La 1 HD", "Spain")],
                ImmutableDictionary<string, string>.Empty),
            null,
            null,
            TimeSpan.FromMilliseconds(100));

        catalog.Query(new PlaylistQuery());
        catalog.IsGroupKeysCached.Should().BeTrue();

        var deadline = Stopwatch.StartNew();
        while (catalog.IsGroupKeysCached && deadline.Elapsed < TimeSpan.FromSeconds(5))
        {
            Thread.Yield();
        }

        catalog.IsGroupKeysCached.Should().BeFalse();
        catalog.Query(new PlaylistQuery()).TotalCount.Should().Be(1);
        catalog.IsGroupKeysCached.Should().BeTrue();
    }

    internal static PlaylistCatalog Catalog(params PlaylistEntry[] entries) =>
        Catalog(null, entries);

    internal static PlaylistCatalog Catalog(PlaylistCatalogOptions? options, params PlaylistEntry[] entries) =>
        new(
            new M3uPlaylist([.. entries], ImmutableDictionary<string, string>.Empty),
            options);

    internal static PlaylistEntry Live(string title, string? group = null, string? tvgId = null) =>
        new(1, title, new Uri("http://example.test/live"), tvgId: tvgId, group: group);

    private static PlaylistEntry Movie(string title, string? group = null) =>
        new(1, title, new Uri("http://example.test/movie"), group: group, kind: ContentKind.Movie);

    private static PlaylistEntry Episode(string title, string? group = null) =>
        new(1, title, new Uri("http://example.test/episode"), group: group, kind: ContentKind.Episode);
}
