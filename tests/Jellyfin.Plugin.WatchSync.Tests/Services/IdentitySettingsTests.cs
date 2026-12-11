using Jellyfin.Plugin.WatchSync.Configuration;
using Jellyfin.Plugin.WatchSync.Services;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class IdentitySettingsTests
{
    // Guards a change of the configuration defaults: new installs would group copies differently.
    [Fact]
    public void Default_TmdbImdbForMovies_TvdbImdbForSeries_NoTitleFallback()
    {
        var settings = IdentitySettings.Default;

        Assert.Equal(["Tmdb", "Imdb"], settings.MovieProviders);
        Assert.Equal(["Tvdb", "Imdb"], settings.SeriesProviders);
        Assert.False(settings.TitleFallback);
    }

    [Fact]
    public void From_TmdbUnchecked_MoviesUseImdbOnly()
    {
        var settings = IdentitySettings.From(new PluginConfiguration { UseTmdbId = false });

        Assert.Equal(["Imdb"], settings.MovieProviders);
        Assert.Equal(["Tvdb", "Imdb"], settings.SeriesProviders);
    }

    [Fact]
    public void From_TvdbUnchecked_SeriesUseImdbOnly()
    {
        var settings = IdentitySettings.From(new PluginConfiguration { UseTvdbId = false });

        Assert.Equal(["Tmdb", "Imdb"], settings.MovieProviders);
        Assert.Equal(["Imdb"], settings.SeriesProviders);
    }

    [Fact]
    public void From_ImdbUnchecked_DroppedForMoviesAndSeries()
    {
        var settings = IdentitySettings.From(new PluginConfiguration { UseImdbId = false });

        Assert.Equal(["Tmdb"], settings.MovieProviders);
        Assert.Equal(["Tvdb"], settings.SeriesProviders);
    }

    [Fact]
    public void From_TitleYearFallbackChecked_EnablesTitleFallback()
    {
        var settings = IdentitySettings.From(new PluginConfiguration { UseTitleYearFallback = true });

        Assert.True(settings.TitleFallback);
    }
}
