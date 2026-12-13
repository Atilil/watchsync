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
        var a = new Named("a", Movie(("Tmdb", "1")));
        var b = new Named("b", Movie(("Tmdb", "1"), ("Imdb", "tt1")));
        var c = new Named("c", Movie(("Imdb", "tt1")));

        var result = Build([a, b, c]);

        Assert.Equal([["a", "b", "c"]], GroupNames(result));
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void CopyMatchingTwoConflictingCopies_IsAmbiguous_AndTheOthersStayAlone()
    {
        // A and C disagree on Imdb, B matches both through Tmdb.
        var a = new Named("a", Movie(("Tmdb", "1"), ("Imdb", "tt-y")));
        var b = new Named("b", Movie(("Tmdb", "1")));
        var c = new Named("c", Movie(("Tmdb", "1"), ("Imdb", "tt-x")));

        var result = Build([a, b, c]);

        Assert.Empty(result.Groups);
        var ambiguous = Assert.Single(result.Ambiguous);
        Assert.Equal("b", ambiguous.Copy.Name);
        Assert.Equal(["a", "c"], Names(ambiguous.ConflictingWith));
    }

    [Fact]
    public void Group_ListsItsCopiesInAscendingOrder()
    {
        // The middle copy comes last, so walking the links from A meets C before B.
        var a = new Named("a", Movie(("Tmdb", "1")));
        var b = new Named("b", Movie(("Imdb", "tt1")));
        var c = new Named("c", Movie(("Tmdb", "1"), ("Imdb", "tt1")));

        var result = Build([a, b, c]);

        Assert.Equal([["a", "b", "c"]], GroupNames(result));
    }

    [Fact]
    public void CopiesSharingOneFactsInstance_StayDistinct()
    {
        // Every copy returns the same facts instance: a grouping that told copies apart by their facts would merge them.
        var facts = Movie(("Tmdb", "1"));
        Named[] copies = [new("a", facts), new("b", facts), new("c", facts)];

        var result = Build(copies);

        Assert.Equal([["a", "b", "c"]], GroupNames(result));
    }

    [Fact]
    public void LongChainLeftAfterSettingCopiesAside_NeverReachesThroughThem()
    {
        // A, C and Y disagree pairwise on P2. B (A/C) and W (A/Y) are set aside first; then C-D-E-Y
        // is a long chain. Reaching through B or W would wrongly set A aside and break up A + A2.
        string[] providers = ["P1", "P2", "P3", "P4", "P5", "P6", "P7"];
        var a = new Named("a", Movie(("P1", "1"), ("P2", "a")));
        var a2 = new Named("a2", Movie(("P2", "a")));
        var b = new Named("b", Movie(("P1", "1"), ("P3", "3")));
        var w = new Named("w", Movie(("P1", "1"), ("P4", "4")));
        var c = new Named("c", Movie(("P2", "c"), ("P3", "3"), ("P5", "5")));
        var d = new Named("d", Movie(("P5", "5"), ("P6", "6")));
        var e = new Named("e", Movie(("P6", "6"), ("P7", "7")));
        var y = new Named("y", Movie(("P2", "y"), ("P4", "4"), ("P7", "7")));

        var result = Build([a, a2, b, w, c, d, e, y], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Equal([["a", "a2"]], GroupNames(result));
        Assert.Equal(["b", "w", "d", "e"], result.Ambiguous.Select(x => x.Copy.Name));
        Assert.Equal(["c", "y"], Names(result.Ambiguous.Single(x => x.Copy.Name == "d").ConflictingWith));
    }

    [Fact]
    public void ConflictAtTheEndsOfALongChain_SetsAsideEveryCopyInBetween()
    {
        // A-B-C-D, each linked to the next by a different provider; only A and D disagree.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb"];
        var a = new Named("a", Movie(("Tmdb", "1"), ("Imdb", "tt-y")));
        var b = new Named("b", Movie(("Tmdb", "1"), ("Trakt", "5")));
        var c = new Named("c", Movie(("Trakt", "5"), ("Tvdb", "7")));
        var d = new Named("d", Movie(("Tvdb", "7"), ("Imdb", "tt-x")));

        var result = Build([a, b, c, d], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Empty(result.Groups);
        Assert.Equal(["b", "c"], result.Ambiguous.Select(x => x.Copy.Name));
        Assert.All(result.Ambiguous, x => Assert.Equal(["a", "d"], Names(x.ConflictingWith)));
    }

    [Fact]
    public void DeadEndHangingOffALongChain_IsSetAsideToo()
    {
        // A-B-C-D as above, plus E linked only to B and F only to E. E and F lie on no path between
        // A and D, but reach both through B, whose ids are in doubt: ADR 0001 leaves them untouched.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb", "P5", "P6"];
        var a = new Named("a", Movie(("Tmdb", "1"), ("Imdb", "tt-y")));
        var b = new Named("b", Movie(("Tmdb", "1"), ("Trakt", "5"), ("P5", "e")));
        var c = new Named("c", Movie(("Trakt", "5"), ("Tvdb", "7")));
        var d = new Named("d", Movie(("Tvdb", "7"), ("Imdb", "tt-x")));
        var e = new Named("e", Movie(("P5", "e"), ("P6", "f")));
        var f = new Named("f", Movie(("P6", "f")));

        var result = Build([a, b, c, d, e, f], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Empty(result.Groups);
        Assert.Equal(["b", "c", "e", "f"], result.Ambiguous.Select(x => x.Copy.Name));
        Assert.All(result.Ambiguous, x => Assert.Equal(["a", "d"], Names(x.ConflictingWith)));
    }

    [Fact]
    public void CopyHangingOffAnEndOfALongChain_StaysGroupedWithThatEnd()
    {
        // A-B-C-D as above, plus E linked only to A: it reaches D only through A, so it is not in doubt.
        string[] providers = ["Tmdb", "Imdb", "Trakt", "Tvdb", "P5"];
        var a = new Named("a", Movie(("Tmdb", "1"), ("Imdb", "tt-y"), ("P5", "e")));
        var b = new Named("b", Movie(("Tmdb", "1"), ("Trakt", "5")));
        var c = new Named("c", Movie(("Trakt", "5"), ("Tvdb", "7")));
        var d = new Named("d", Movie(("Tvdb", "7"), ("Imdb", "tt-x")));
        var e = new Named("e", Movie(("P5", "e")));

        var result = Build([a, b, c, d, e], IdentitySettings.Default with { MovieProviders = providers });

        Assert.Equal([["a", "e"]], GroupNames(result));
        Assert.Equal(["b", "c"], result.Ambiguous.Select(x => x.Copy.Name));
    }

    [Fact]
    public void CopyLinkedOnlyToOneSideOfAConflict_StaysGroupedWithIt()
    {
        // B is ambiguous (A and C disagree); D only links to C, so C and D still form a group.
        var a = new Named("a", Movie(("Tmdb", "1"), ("Imdb", "tt-y")));
        var b = new Named("b", Movie(("Tmdb", "1")));
        var c = new Named("c", Movie(("Tmdb", "1"), ("Imdb", "tt-x")));
        var d = new Named("d", Movie(("Imdb", "tt-x")));

        var result = Build([a, b, c, d]);

        Assert.Equal([["c", "d"]], GroupNames(result));
        Assert.Equal(["b"], result.Ambiguous.Select(x => x.Copy.Name));
    }

    [Fact]
    public void TwoUnrelatedMovies_AreTwoGroups()
    {
        var result = Build(
        [
            new Named("a", Movie(("Tmdb", "1"))),
            new Named("b", Movie(("Tmdb", "2"))),
            new Named("c", Movie(("Tmdb", "1"))),
            new Named("d", Movie(("Tmdb", "2")))
        ]);

        Assert.Equal([["a", "c"], ["b", "d"]], GroupNames(result));
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void MovieAndEpisodeSharingAnId_AreNotGrouped()
    {
        var movie = new Named("movie", Movie(("Imdb", "tt1")));
        var episode = new Named("episode", Episode(1, 1, ("Imdb", "tt1")));

        var result = Build([movie, episode]);

        Assert.Empty(result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void EpisodesOfTheSameSeries_GroupOnlyWithTheSameSeasonAndEpisode()
    {
        var s1e1 = new Named("s1e1", Episode(1, 1, ("Tvdb", "81189")));
        var s1e2 = new Named("s1e2", Episode(1, 2, ("Tvdb", "81189")));
        var s2e1 = new Named("s2e1", Episode(2, 1, ("Tvdb", "81189")));
        var s1e1Copy = new Named("s1e1Copy", Episode(1, 1, ("Tvdb", "81189")));

        var result = Build([s1e1, s1e2, s2e1, s1e1Copy]);

        Assert.Equal([["s1e1", "s1e1Copy"]], GroupNames(result));
        Assert.Empty(result.Ambiguous);
    }

    [Fact]
    public void TitleFallback_GroupsMoviesWithoutSharedIds()
    {
        var a = new Named("a", TitledMovie("Heat", 1995));
        var b = new Named("b", TitledMovie("Heat", 1995, ("Tmdb", "949")));

        Assert.Empty(Build([a, b]).Groups);
        Assert.Equal([["a", "b"]], GroupNames(Build([a, b], IdentitySettings.Default with { TitleFallback = true })));
    }

    [Fact]
    public void TitleFallback_NeverOverridesAnIdDisagreement()
    {
        // A remake with the same title and year, and an untagged copy matching both by title.
        var original = new Named("original", TitledMovie("Heat", 1995, ("Tmdb", "949")));
        var remake = new Named("remake", TitledMovie("Heat", 1995, ("Tmdb", "1234")));
        var untagged = new Named("untagged", TitledMovie("Heat", 1995));

        var result = Build([original, remake, untagged], IdentitySettings.Default with { TitleFallback = true });

        Assert.Empty(result.Groups);
        var ambiguous = Assert.Single(result.Ambiguous);
        Assert.Equal("untagged", ambiguous.Copy.Name);
        Assert.Equal(["original", "remake"], Names(ambiguous.ConflictingWith));
    }

    [Fact]
    public void CopiesWithoutAnyOtherCopy_AreDropped()
    {
        var result = Build(
            [new Named("a", Movie(("Tmdb", "1"))), new Named("b", Movie(("Tmdb", "2"))), new Named("c", Movie())]);

        Assert.Empty(result.Groups);
        Assert.Empty(result.Ambiguous);
    }

    private static CopyGroups<Named> Build(IReadOnlyList<Named> copies, IdentitySettings? settings = null)
        => CopyGrouping.Build(copies, c => c.Facts, settings);

    private static List<List<string>> GroupNames(CopyGroups<Named> result)
        => result.Groups.Select(Names).ToList();

    private static List<string> Names(IEnumerable<Named> copies)
        => copies.Select(c => c.Name).ToList();

    private static MediaFacts TitledMovie(string title, int year, params (string Provider, string Id)[] ids)
        => new(MediaKind.Movie, Ids(ids), Title: title, Year: year);

    private static MediaFacts Episode(int season, int episode, params (string Provider, string Id)[] seriesIds)
        => new(MediaKind.Episode, Ids(), Ids(seriesIds), season, episode);

    private static MediaFacts Movie(params (string Provider, string Id)[] ids)
        => new(MediaKind.Movie, Ids(ids));

    private static Dictionary<string, string> Ids(params (string Provider, string Id)[] ids)
        => ids.ToDictionary(i => i.Provider, i => i.Id, StringComparer.OrdinalIgnoreCase);

    private sealed record Named(string Name, MediaFacts Facts);
}
