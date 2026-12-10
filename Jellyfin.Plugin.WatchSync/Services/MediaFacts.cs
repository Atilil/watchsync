using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// The kinds of media WatchSync can match.
/// </summary>
public enum MediaKind
{
    /// <summary>A movie.</summary>
    Movie,

    /// <summary>A TV episode.</summary>
    Episode
}

/// <summary>
/// Plain description of a library item, holding only what identity matching needs.
/// Kept free of Jellyfin types so the matching rule can be unit-tested without a server.
/// </summary>
/// <param name="Kind">Movie or episode.</param>
/// <param name="ProviderIds">The item's own provider ids (e.g. Tmdb, Imdb).</param>
/// <param name="SeriesProviderIds">For an episode, the provider ids of its series.</param>
/// <param name="Season">For an episode, its season number.</param>
/// <param name="Episode">For an episode, its episode number.</param>
/// <param name="Title">The item's title, used only by the optional title + year fallback.</param>
/// <param name="Year">The production year, used only by the optional title + year fallback.</param>
public sealed record MediaFacts(
    MediaKind Kind,
    IReadOnlyDictionary<string, string> ProviderIds,
    IReadOnlyDictionary<string, string>? SeriesProviderIds = null,
    int? Season = null,
    int? Episode = null,
    string? Title = null,
    int? Year = null)
{
    /// <summary>The provider ids, plus the series ids and numbers for an episode, for the log.</summary>
    /// <returns>A short description of the ids.</returns>
    public string Describe()
    {
        static string Ids(IReadOnlyDictionary<string, string>? ids)
            => ids is null || ids.Count == 0 ? "none" : string.Join(", ", ids.Select(i => $"{i.Key}={i.Value}"));

        return Kind == MediaKind.Episode
            ? $"[series {Ids(SeriesProviderIds)}, S{Season}E{Episode}]"
            : $"[{Ids(ProviderIds)}]";
    }
}
