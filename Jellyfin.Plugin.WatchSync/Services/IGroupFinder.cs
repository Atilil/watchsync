using System.Collections.Generic;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Finds the group of copies (same movie or episode in other libraries) an item belongs to.
/// </summary>
public interface IGroupFinder
{
    /// <summary>
    /// Finds the group holding the item: the same grouping as the full sync (<see cref="CopyGrouping"/>).
    /// </summary>
    /// <param name="item">The copy that changed.</param>
    /// <param name="settings">Settings of the running sync.</param>
    /// <returns>The copies of the group, the item included; empty when the item is alone, ambiguous or excluded.</returns>
    IReadOnlyList<BaseItem> FindGroup(BaseItem item, SyncSettings settings);
}
