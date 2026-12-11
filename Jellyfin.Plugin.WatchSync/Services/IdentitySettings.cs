using System.Collections.Generic;
using Jellyfin.Plugin.WatchSync.Configuration;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// The settings that decide the identity: which providers identify a movie and a series, and
/// whether the title fallback applies.
/// </summary>
/// <param name="MovieProviders">Providers whose ids identify a movie.</param>
/// <param name="SeriesProviders">Providers whose ids identify the series of an episode.</param>
/// <param name="TitleFallback">Link movies by normalised title and year when their ids cannot decide.</param>
public sealed record IdentitySettings(
    IReadOnlyList<string> MovieProviders,
    IReadOnlyList<string> SeriesProviders,
    bool TitleFallback = false)
{
    /// <summary>Gets the settings of a configuration left at its defaults.</summary>
    public static IdentitySettings Default { get; } = From(new PluginConfiguration());

    /// <summary>
    /// The settings the administrator chose.
    /// </summary>
    /// <param name="config">Plugin configuration.</param>
    /// <returns>The identity settings matching the configuration.</returns>
    public static IdentitySettings From(PluginConfiguration config)
    {
        var movieProviders = new List<string>();
        if (config.UseTmdbId)
        {
            movieProviders.Add("Tmdb");
        }

        if (config.UseImdbId)
        {
            movieProviders.Add("Imdb");
        }

        var seriesProviders = new List<string>();
        if (config.UseTvdbId)
        {
            seriesProviders.Add("Tvdb");
        }

        if (config.UseImdbId)
        {
            seriesProviders.Add("Imdb");
        }

        return new IdentitySettings(movieProviders, seriesProviders, config.UseTitleYearFallback);
    }
}
