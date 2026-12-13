using System.Collections.Generic;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Reads and writes the watch state of copies, for one user at a time.
/// </summary>
public interface IWatchStateStore
{
    /// <summary>
    /// Reads the watch state of the copies for the user, in one batch.
    /// </summary>
    /// <param name="user">The user whose watch state is read and written.</param>
    /// <param name="copies">The copies the returned view covers.</param>
    /// <returns>A view of the copies' watch state for this user.</returns>
    IWatchStates ForUser(User user, IReadOnlyList<BaseItem> copies);
}
