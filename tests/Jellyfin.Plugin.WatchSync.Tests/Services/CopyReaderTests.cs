using System;
using System.Collections.Generic;
using Jellyfin.Plugin.WatchSync.Services;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class CopyReaderTests
{
    private static readonly CopyReader NoExclusion = new([]);

    // Guards the movie → facts conversion: a lost id or title would stop copies from being grouped.
    [Fact]
    public void Read_Movie_FactsHoldItsIdsTitleAndYear()
    {
        var movie = new Movie
        {
            Name = "Heat",
            ProductionYear = 1995,
            ProviderIds = new Dictionary<string, string> { ["Tmdb"] = "949", ["Imdb"] = "tt0113277" }
        };

        var copy = NoExclusion.Read(movie);

        Assert.NotNull(copy);
        Assert.Same(movie, copy.Item);
        Assert.Equal(MediaKind.Movie, copy.Facts.Kind);
        Assert.Equal("949", copy.Facts.ProviderIds["Tmdb"]);
        Assert.Equal("tt0113277", copy.Facts.ProviderIds["Imdb"]);
        Assert.Equal("Heat", copy.Facts.Title);
        Assert.Equal(1995, copy.Facts.Year);
    }

    // Guards the kinds WatchSync syncs: a series read as a copy would be grouped with its own episodes' ids.
    [Fact]
    public void Read_Series_IsNoCopy()
    {
        var series = new Series { ProviderIds = new Dictionary<string, string> { ["Tvdb"] = "81189" } };

        Assert.Null(NoExclusion.Read(series));
    }

    // Guards the ambiguous copy logs of both syncs: the administrator finds the copies to fix by this name, id and ids.
    [Fact]
    public void DescribeConflicts_ListsEachConflictingCopyWithItsIds()
    {
        var copies = new List<Copy>
        {
            MovieCopy("aaaaaaaa-0000-0000-0000-000000000001", "Heat", new() { ["Tmdb"] = "949" }),
            MovieCopy("aaaaaaaa-0000-0000-0000-000000000002", "Heat 4K", new() { ["Tmdb"] = "949", ["Imdb"] = "tt0113277" }),
            MovieCopy("aaaaaaaa-0000-0000-0000-000000000003", "Heat (1986)", new() { ["Tmdb"] = "11111" }),
        };

        var description = Copy.DescribeConflicts(new AmbiguousCopy<Copy>(copies[1], [copies[0], copies[2]]));

        Assert.Equal(
            "Heat (aaaaaaaa-0000-0000-0000-000000000001) [Tmdb=949]; Heat (1986) (aaaaaaaa-0000-0000-0000-000000000003) [Tmdb=11111]",
            description);
    }

    private static Copy MovieCopy(string id, string name, Dictionary<string, string> ids)
        => new(new Movie { Id = Guid.Parse(id), Name = name }, new MediaFacts(MediaKind.Movie, ids));
}
