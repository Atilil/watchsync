using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.WatchSync.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Turns library items into copies the same way for live sync and full sync.
/// </summary>
public sealed class CopyReader
{
    private readonly IReadOnlyCollection<string> _excludedLibraryIds;

    /// <summary>
    /// Initializes a new instance of the <see cref="CopyReader"/> class.
    /// </summary>
    /// <param name="excludedLibraryIds">Ids of the libraries whose items are never copies.</param>
    public CopyReader(IReadOnlyCollection<string> excludedLibraryIds)
    {
        _excludedLibraryIds = excludedLibraryIds;
    }

    /// <summary>
    /// A reader skipping the libraries the administrator excluded.
    /// </summary>
    /// <param name="config">Plugin configuration.</param>
    /// <returns>The reader matching the configuration.</returns>
    public static CopyReader From(PluginConfiguration config) => new(config.ExcludedLibraryIds ?? new List<string>());

    /// <summary>
    /// Reads an item as a copy.
    /// </summary>
    /// <param name="item">The library item.</param>
    /// <returns>The copy, or null for an item that is not a movie or episode, or that sits in an excluded library.</returns>
    public Copy? Read(BaseItem item)
    {
        var facts = ToFacts(item);
        return facts is null || IsInExcludedLibrary(item) ? null : new Copy(item, facts);
    }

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

    private static MediaFacts? ToFacts(BaseItem item) => item switch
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

    private bool IsInExcludedLibrary(BaseItem item)
    {
        if (_excludedLibraryIds.Count == 0)
        {
            return false;
        }

        Guid? libraryId = GetLibrary(item)?.Id ?? item.ParentId;
        return libraryId is not null && _excludedLibraryIds.Contains(libraryId.Value.ToString());
    }
}
