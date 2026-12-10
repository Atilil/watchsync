using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.WatchSync.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Finds the group of copies of an item (same movie or episode in other libraries).
/// Candidates are fetched by provider id, confirmed with <see cref="MediaIdentity"/>, then grouped
/// with <see cref="CopyGrouping"/> like the full sync does.
/// </summary>
public class MediaMatcher : IMediaMatcher
{
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<MediaMatcher> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaMatcher"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="logger">Logger.</param>
    public MediaMatcher(ILibraryManager libraryManager, ILogger<MediaMatcher> logger)
    {
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<BaseItem> FindGroup(BaseItem item)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var excludedLibraries = config.ExcludedLibraryIds ?? new List<string>();
        var movieProviders = MovieProviders(config);
        var seriesProviders = SeriesProviders(config);
        var itemFacts = ToFacts(item);
        if (itemFacts is null || IsInExcludedLibrary(item, excludedLibraries))
        {
            return Array.Empty<BaseItem>();
        }

        // The full sync groups a whole set of linked copies at once. Follow the candidates of the
        // candidates until that set is complete, so a disagreement further along is seen here too.
        var items = new List<BaseItem> { item };
        var facts = new List<MediaFacts> { itemFacts };
        var found = new HashSet<Guid> { item.Id };
        for (var next = 0; next < items.Count; next++)
        {
            foreach (var candidate in FindCandidates(items[next], facts[next], config))
            {
                if (found.Contains(candidate.Id) || IsInExcludedLibrary(candidate, excludedLibraries))
                {
                    continue;
                }

                var candidateFacts = ToFacts(candidate);
                if (candidateFacts is not null && MediaIdentity.AreSame(
                    facts[next],
                    candidateFacts,
                    movieProviders,
                    seriesProviders,
                    config.UseTitleYearFallback))
                {
                    found.Add(candidate.Id);
                    items.Add(candidate);
                    facts.Add(candidateFacts);
                }
            }
        }

        var grouping = CopyGrouping.Build(
            facts,
            movieProviders,
            seriesProviders,
            config.UseTitleYearFallback);

        // Debug only: the full sync already warns once per ambiguous copy, live sync would on every playback.
        var ambiguous = grouping.Ambiguous.FirstOrDefault(a => a.Index == 0);
        if (ambiguous is not null)
        {
            _logger.LogDebug(
                "Live sync skipped, ambiguous copy: {ItemName} ({ItemId}) {Ids}, conflicting copies: {Conflicts}",
                item.Name,
                item.Id,
                itemFacts.Describe(),
                string.Join("; ", ambiguous.ConflictingWith.Select(i => $"{items[i].Name} ({items[i].Id}) {facts[i].Describe()}")));
            return Array.Empty<BaseItem>();
        }

        var group = grouping.Groups.FirstOrDefault(g => g.Contains(0));
        if (group is null)
        {
            _logger.LogDebug("Live sync skipped, no other copy of {ItemName} ({ItemId})", item.Name, item.Id);
            return Array.Empty<BaseItem>();
        }

        return group.Select(i => items[i]).ToList();
    }

    /// <summary>
    /// Translates a Jellyfin item into the plain facts used by <see cref="MediaIdentity"/>.
    /// Returns null for item types WatchSync does not handle.
    /// </summary>
    /// <param name="item">The Jellyfin item.</param>
    /// <returns>The item's facts, or null.</returns>
    public static MediaFacts? ToFacts(BaseItem item) => item switch
    {
        Movie movie => new MediaFacts(MediaKind.Movie, movie.ProviderIds, Title: movie.Name, Year: movie.ProductionYear),
        Episode episode => new MediaFacts(
            MediaKind.Episode,
            episode.ProviderIds,
            episode.Series?.ProviderIds,
            episode.ParentIndexNumber,
            episode.IndexNumber),
        _ => null
    };

    private List<BaseItem> FindCandidates(BaseItem item, MediaFacts facts, PluginConfiguration config)
        => item is Episode episode
            ? FindEpisodeCandidates(episode, config)
            : FindMovieCandidates(facts, config);

    private List<BaseItem> FindMovieCandidates(MediaFacts source, PluginConfiguration config)
    {
        var candidates = new List<BaseItem>();

        var ids = KnownIds(source.ProviderIds, MovieProviders(config));
        if (ids.Count > 0)
        {
            candidates.AddRange(_libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie],
                HasAnyProviderId = ids,
                IsVirtualItem = false,
                Recursive = true
            }));
        }

        // The title + year fallback cannot be queried by id: fetch the movies of the same year.
        if (config.UseTitleYearFallback && source.Year is not null)
        {
            candidates.AddRange(_libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = [BaseItemKind.Movie],
                Years = [source.Year.Value],
                IsVirtualItem = false,
                Recursive = true
            }));
        }

        return candidates.DistinctBy(item => item.Id).ToList();
    }

    private List<BaseItem> FindEpisodeCandidates(Episode episode, PluginConfiguration config)
    {
        var seriesIds = KnownIds(episode.Series?.ProviderIds, SeriesProviders(config));
        if (seriesIds.Count == 0 || episode.ParentIndexNumber is null || episode.IndexNumber is null)
        {
            return [];
        }

        var series = _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Series],
            HasAnyProviderId = seriesIds,
            Recursive = true
        });
        if (series.Count == 0)
        {
            return [];
        }

        return _libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Episode],
            AncestorIds = series.Select(s => s.Id).ToArray(),
            ParentIndexNumber = episode.ParentIndexNumber,
            IndexNumber = episode.IndexNumber,
            IsVirtualItem = false,
            Recursive = true
        }).ToList();
    }

    /// <summary>
    /// The subset of <paramref name="ids"/> limited to the given providers, ready for a query.
    /// </summary>
    private static Dictionary<string, string> KnownIds(IReadOnlyDictionary<string, string>? ids, IReadOnlyList<string> providers)
    {
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (ids is null)
        {
            return known;
        }

        foreach (var provider in providers)
        {
            if (ids.TryGetValue(provider, out var id) && !string.IsNullOrEmpty(id))
            {
                known[provider] = id;
            }
        }

        return known;
    }

    internal static List<string> MovieProviders(PluginConfiguration config)
    {
        var providers = new List<string>();
        if (config.UseTmdbId)
        {
            providers.Add("Tmdb");
        }

        if (config.UseImdbId)
        {
            providers.Add("Imdb");
        }

        return providers;
    }

    internal static List<string> SeriesProviders(PluginConfiguration config)
    {
        var providers = new List<string>();
        if (config.UseTvdbId)
        {
            providers.Add("Tvdb");
        }

        if (config.UseImdbId)
        {
            providers.Add("Imdb");
        }

        return providers;
    }

    internal static bool IsInExcludedLibrary(BaseItem item, List<string> excludedLibraries)
    {
        if (excludedLibraries.Count == 0)
        {
            return false;
        }

        var libraryId = GetLibraryId(item);
        return libraryId is not null && excludedLibraries.Contains(libraryId.Value.ToString());
    }

    private static Guid? GetLibraryId(BaseItem item) => GetLibrary(item)?.Id ?? item.ParentId;

    /// <summary>
    /// The library (top-level folder) holding the item, or null when it cannot be found.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns>The library folder, or null.</returns>
    internal static Folder? GetLibrary(BaseItem item)
    {
        var parent = item;
        while (parent != null)
        {
            if (parent is Folder folder && folder.IsTopParent)
            {
                return folder;
            }

            parent = parent.GetParent();
        }

        return null;
    }
}
