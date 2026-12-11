using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.WatchSync.Services;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class CopyGroupingTests
{
    [Fact]
    public void ConflictFreeChain_IsOneGroup()
    {
        // A and C share no id, but disagree on nothing: B links them.
        var a = Movie(("Tmdb", "1"));
        var b = Movie(("Tmdb", "1"), ("Imdb", "tt1"));
        var c = Movie(("Imdb", "tt1"));

        var result = CopyGrouping.Build([a, b, c]);

        Assert.Equal([[0, 1, 2]], result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void CopyMatchingTwoConflictingCopies_IsAmbiguous_AndTheOthersStayAlone()
    {
        // A and C disagree on Imdb, B matches both through Tmdb.
        var a = Movie(("Tmdb", "1"), ("Imdb", "tt-y"));
        var b = Movie(("Tmdb", "1"));
        var c = Movie(("Tmdb", "1"), ("Imdb", "tt-x"));

        var result = CopyGrouping.Build([a, b, c]);

        Assert.Empty(result.Groups);
        var ambiguous = Assert.Single(result.Ambiguous);
        Assert.Equal(1, ambiguous.Index);
        Assert.Equal([0, 2], ambiguous.ConflictingWith);
    }

    [Fact]
    public void Group_ListsItsCopiesInAscendingOrder()
    {
        // The middle copy comes last, so walking the links from A meets C before B.
        var a = Movie(("Tmdb", "1"));
        var b = Movie(("Imdb", "tt1"));
        var c = Movie(("Tmdb", "1"), ("Imdb", "tt1"));

        var result = CopyGrouping.Build([a, b, c]);

        Assert.Equal([[0, 1, 2]], result.Groups);
    }

    [Fact]
    public void LongChainLeftAfterSettingCopiesAside_NeverReachesThroughThem()
    {
        // A, C and Y disagree pairwise on P2. B (A/C) and W (A/Y) are set aside first; then C-D-E-Y
        // is a long chain. Reaching through B or W would wrongly set A aside and break up A + A2.
        string[] providers = ["P1", "P2", "P3", "P4", "P5", "P6", "P7"];
        var a = Movie(("P1", "1"), ("P2", "a"));
        var a2 = Movie(("P2", "a"));
        var b = Movie(("P1", "1"), ("P3", "3"));
        var w = Movie(("P1", "1"), ("P4", "4"));
        var c = Movie(("P2", "c"), ("P3", "3"), ("P5", "5"));
        var d = Movie(("P5", "5"), ("P6", "6"));
        var e = Movie(("P6", "6"), ("P7", "7"));
        var y = Movie(("P2", "y"), ("P4", "4"), ("P7", "7"));

        var result = CopyGrouping.Build([a, a2, b, w, c, d, e, y], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Equal([[0, 1]], result.Groups);
        Assert.Equal([2, 3, 5, 6], result.Ambiguous.Select(x => x.Index));
        Assert.Equal([4, 7], result.Ambiguous.Single(x => x.Index == 5).ConflictingWith);
    }

    [Fact]
    public void ConflictAtTheEndsOfALongChain_SetsAsideEveryCopyInBetween()
    {
        // A-B-C-D, each linked to the next by a different provider; only A and D disagree.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb"];
        var a = Movie(("Tmdb", "1"), ("Imdb", "tt-y"));
        var b = Movie(("Tmdb", "1"), ("Trakt", "5"));
        var c = Movie(("Trakt", "5"), ("Tvdb", "7"));
        var d = Movie(("Tvdb", "7"), ("Imdb", "tt-x"));

        var result = CopyGrouping.Build([a, b, c, d], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Empty(result.Groups);
        Assert.Equal([1, 2], result.Ambiguous.Select(x => x.Index));
        Assert.All(result.Ambiguous, x => Assert.Equal([0, 3], x.ConflictingWith));
    }

    [Fact]
    public void DeadEndHangingOffALongChain_IsSetAsideToo()
    {
        // A-B-C-D as above, plus E linked only to B and F only to E. E and F lie on no path between
        // A and D, but reach both through B, whose ids are in doubt: ADR 0001 leaves them untouched.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb", "P5", "P6"];
        var a = Movie(("Tmdb", "1"), ("Imdb", "tt-y"));
        var b = Movie(("Tmdb", "1"), ("Trakt", "5"), ("P5", "e"));
        var c = Movie(("Trakt", "5"), ("Tvdb", "7"));
        var d = Movie(("Tvdb", "7"), ("Imdb", "tt-x"));
        var e = Movie(("P5", "e"), ("P6", "f"));
        var f = Movie(("P6", "f"));

        var result = CopyGrouping.Build([a, b, c, d, e, f], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Empty(result.Groups);
        Assert.Equal([1, 2, 4, 5], result.Ambiguous.Select(x => x.Index));
        Assert.All(result.Ambiguous, x => Assert.Equal([0, 3], x.ConflictingWith));
    }

    [Fact]
    public void CopyHangingOffAnEndOfALongChain_StaysGroupedWithThatEnd()
    {
        // A-B-C-D as above, plus E linked only to A: it reaches D only through A, so it is not in doubt.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb", "P5"];
        var a = Movie(("Tmdb", "1"), ("Imdb", "tt-y"), ("P5", "e"));
        var b = Movie(("Tmdb", "1"), ("Trakt", "5"));
        var c = Movie(("Trakt", "5"), ("Tvdb", "7"));
        var d = Movie(("Tvdb", "7"), ("Imdb", "tt-x"));
        var e = Movie(("P5", "e"));

        var result = CopyGrouping.Build([a, b, c, d, e], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Equal([[0, 4]], result.Groups);
        Assert.Equal([1, 2], result.Ambiguous.Select(x => x.Index));
    }

    [Fact]
    public void CopyLinkedOnlyToOneSideOfAConflict_StaysGroupedWithIt()
    {
        // B is ambiguous (A and C disagree); D only links to C, so C and D still form a group.
        var a = Movie(("Tmdb", "1"), ("Imdb", "tt-y"));
        var b = Movie(("Tmdb", "1"));
        var c = Movie(("Tmdb", "1"), ("Imdb", "tt-x"));
        var d = Movie(("Imdb", "tt-x"));

        var result = CopyGrouping.Build([a, b, c, d]);

        Assert.Equal([[2, 3]], result.Groups);
        Assert.Equal([1], result.Ambiguous.Select(x => x.Index));
    }

    [Fact]
    public void TwoUnrelatedMovies_AreTwoGroups()
    {
        var result = CopyGrouping.Build(
            [Movie(("Tmdb", "1")), Movie(("Tmdb", "2")), Movie(("Tmdb", "1")), Movie(("Tmdb", "2"))]);

        Assert.Equal([[0, 2], [1, 3]], result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void MovieAndEpisodeSharingAnId_AreNotGrouped()
    {
        var movie = Movie(("Imdb", "tt1"));
        var episode = Episode(1, 1, ("Imdb", "tt1"));

        var result = CopyGrouping.Build([movie, episode]);

        Assert.Empty(result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void EpisodesOfTheSameSeries_GroupOnlyWithTheSameSeasonAndEpisode()
    {
        var s1e1 = Episode(1, 1, ("Tvdb", "81189"));
        var s1e2 = Episode(1, 2, ("Tvdb", "81189"));
        var s2e1 = Episode(2, 1, ("Tvdb", "81189"));
        var s1e1Copy = Episode(1, 1, ("Tvdb", "81189"));

        var result = CopyGrouping.Build([s1e1, s1e2, s2e1, s1e1Copy]);

        Assert.Equal([[0, 3]], result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void TitleFallback_GroupsMoviesWithoutSharedIds()
    {
        var a = TitledMovie("Heat", 1995);
        var b = TitledMovie("Heat", 1995, ("Tmdb", "949"));

        Assert.Empty(CopyGrouping.Build([a, b]).Groups);
        Assert.Equal([[0, 1]], CopyGrouping.Build([a, b], IdentitySettings.Default with { TitleFallback = true }).Groups);
    }

    [Fact]
    public void TitleFallback_NeverOverridesAnIdDisagreement()
    {
        // A remake with the same title and year, and an untagged copy matching both by title.
        var original = TitledMovie("Heat", 1995, ("Tmdb", "949"));
        var remake = TitledMovie("Heat", 1995, ("Tmdb", "1234"));
        var untagged = TitledMovie("Heat", 1995);

        var result = CopyGrouping.Build([original, remake, untagged], IdentitySettings.Default with { TitleFallback = true });

        Assert.Empty(result.Groups);
        var ambiguous = Assert.Single(result.Ambiguous);
        Assert.Equal(2, ambiguous.Index);
        Assert.Equal([0, 1], ambiguous.ConflictingWith);
    }

    [Fact]
    public void CopiesWithoutAnyOtherCopy_AreDropped()
    {
        var result = CopyGrouping.Build([Movie(("Tmdb", "1")), Movie(("Tmdb", "2")), Movie()]);

        Assert.Empty(result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    private static MediaFacts TitledMovie(string title, int year, params (string Provider, string Id)[] ids)
        => new(MediaKind.Movie, Ids(ids), Title: title, Year: year);

    private static MediaFacts Episode(int season, int episode, params (string Provider, string Id)[] seriesIds)
        => new(MediaKind.Episode, Ids(), Ids(seriesIds), season, episode);

    private static MediaFacts Movie(params (string Provider, string Id)[] ids)
        => new(MediaKind.Movie, Ids(ids));

    private static Dictionary<string, string> Ids(params (string Provider, string Id)[] ids)
        => ids.ToDictionary(i => i.Provider, i => i.Id, StringComparer.OrdinalIgnoreCase);
}
