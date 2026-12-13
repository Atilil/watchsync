using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.WatchSync.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Finds the group of copies of an item (same movie or episode in other libraries).
/// Candidates are fetched by provider id, confirmed with <see cref="MediaIdentity"/>, then grouped
/// with <see cref="CopyGrouping"/> like the full sync does.
/// </summary>
public class GroupFinder : IGroupFinder
{
    private readonly ILibraryManager _libraryManager;
    private readonly ILogger<GroupFinder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GroupFinder"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="logger">Logger.</param>
    public GroupFinder(ILibraryManager libraryManager, ILogger<GroupFinder> logger)
    {
        _libraryManager = libraryManager;
        _logger = logger;
    }

    /// <inheritdoc />
    public IReadOnlyList<BaseItem> FindGroup(BaseItem item)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var reader = CopyReader.From(config);
        var identitySettings = IdentitySettings.From(config);
        var itemCopy = reader.Read(item);
        if (itemCopy is null)
        {
            return Array.Empty<BaseItem>();
        }

        // The full sync groups a whole set of linked copies at once. Follow the candidates of the
        // candidates until that set is complete, so a disagreement further along is seen here too.
        var copies = new List<Copy> { itemCopy };
        var found = new HashSet<Guid> { item.Id };
        for (var next = 0; next < copies.Count; next++)
        {
            var copy = copies[next];
            foreach (var candidate in FindCandidates(copy, identitySettings))
            {
                if (found.Contains(candidate.Id))
                {
                    continue;
                }

                var candidateCopy = reader.Read(candidate);
                if (candidateCopy is not null && MediaIdentity.AreSame(copy.Facts, candidateCopy.Facts, identitySettings))
                {
                    found.Add(candidate.Id);
                    copies.Add(candidateCopy);
                }
            }
        }

        var grouping = CopyGrouping.Build(copies, c => c.Facts, identitySettings);

        // Debug only: the full sync already warns once per ambiguous copy, live sync would on every playback.
        var ambiguous = grouping.Ambiguous.FirstOrDefault(a => ReferenceEquals(a.Copy, itemCopy));
        if (ambiguous is not null)
        {
            _logger.LogDebug(
                "Live sync skipped, ambiguous copy: {ItemName} ({ItemId}) {Ids}, conflicting copies: {Conflicts}",
                item.Name,
                item.Id,
                itemCopy.Facts.Describe(),
                Copy.DescribeConflicts(ambiguous));
            return Array.Empty<BaseItem>();
        }

        var group = grouping.Groups.FirstOrDefault(g => g.Any(c => ReferenceEquals(c, itemCopy)));
        if (group is null)
        {
            _logger.LogDebug("Live sync skipped, no other copy of {ItemName} ({ItemId})", item.Name, item.Id);
            return Array.Empty<BaseItem>();
        }

        return group.Select(c => c.Item).ToList();
    }

    private List<BaseItem> FindCandidates(Copy copy, IdentitySettings identitySettings)
        => copy.Item is Episode episode
            ? FindEpisodeCandidates(episode, identitySettings)
            : FindMovieCandidates(copy.Facts, identitySettings);

    private List<BaseItem> FindMovieCandidates(MediaFacts source, IdentitySettings identitySettings)
    {
        var candidates = new List<BaseItem>();

        var ids = KnownIds(source.ProviderIds, identitySettings.MovieProviders);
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
        if (identitySettings.TitleFallback && source.Year is not null)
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

    private List<BaseItem> FindEpisodeCandidates(Episode episode, IdentitySettings identitySettings)
    {
        var seriesIds = KnownIds(episode.Series?.ProviderIds, identitySettings.SeriesProviders);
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
}
