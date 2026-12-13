using AmiIptvParser;

using AwesomeAssertions;

using Xunit;

namespace UnitTest;

public sealed class ChannelGroupingTests
{
    [Theory]
    [InlineData("La 1 HD")]
    [InlineData("La 1")]
    [InlineData("La 1 FHD")]
    [InlineData("LA 1 720")]
    [InlineData("TVE LA 1 ES")]
    public void Should_ShareKeyWithQualityVariants_When_TitleOnlyChangesQuality(string title)
    {
        string key = ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("La 1 HD 1080", "Spain"));

        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live(title, "Spain")).Should().Be(key);
    }

    [Theory]
    [InlineData("M+ HD")]
    [InlineData("M+ SD")]
    [InlineData("M+")]
    public void Should_GroupPlusVariants_When_TitleIsMPlus(string title)
    {
        string key = ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("M+ HD 1080", "Spain"));

        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live(title, "Spain")).Should().Be(key);
        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("M. Originales", "Spain")).Should().NotBe(key);
    }

    [Fact]
    public void Should_IgnoreTvgId_When_TitleLeavesABaseName()
    {
        string key = ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("La 1 HD", "Spain", tvgId: "LA 1 ES"));

        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("La 1 SD", "Spain", tvgId: "LA 1 SD"))
            .Should().Be(key);
    }

    [Fact]
    public void Should_NotGroupGenericNames_When_BaseNameIsTooGeneric()
    {
        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("TV HD", "Spain"))
            .Should().NotBe(ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("TV SD", "Spain")));
    }

    [Fact]
    public void Should_KeepTvToken_When_Normalizing()
    {
        ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("ES - Aragón TV", "Spain"))
            .Should().Be(ChannelGrouping.GroupKey(PlaylistCatalogTests.Live("Aragon TV HD", "Spain")));
    }

    [Fact]
    public void Should_MakeVariantLabelsUnique_When_TitlesRepeat()
    {
        IReadOnlyList<string> labels = ChannelGrouping.VariantLabels(
        [
            PlaylistCatalogTests.Live("AXN HD", "Spain"),
            PlaylistCatalogTests.Live("AXN HD", "Spain"),
            PlaylistCatalogTests.Live("AXN HD", "Regional"),
        ]);

        labels.Should().Equal("AXN HD (Spain) (1)", "AXN HD (Spain) (2)", "AXN HD (Regional)");
    }

    [Theory]
    [InlineData("Show (2024) S01E03", "Show", 1, 3)]
    [InlineData("Aquellos maravillosos años E1", "Aquellos maravillosos años", null, 1)]
    [InlineData("Show T2 E5", "Show", 2, 5)]
    [InlineData("Show Capítulo 4", "Show", null, 4)]
    public void Should_ParseSeriesTitle_When_TitleCarriesSeasonAndEpisode(
        string title,
        string baseTitle,
        int? season,
        int? episode)
    {
        SeriesGrouping.BaseTitle(title).Should().Be(baseTitle);
        SeriesGrouping.SeasonNumber(title).Should().Be(season);
        SeriesGrouping.EpisodeNumber(title).Should().Be(episode);
    }
}
