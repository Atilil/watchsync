using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// The watch state of a set of copies for one user.
/// </summary>
public interface IWatchStates
{
    /// <summary>
    /// Gets the watch state of a copy.
    /// </summary>
    /// <param name="copy">A copy of the set.</param>
    /// <returns>The copy's watch state, or null when its user data cannot be read.</returns>
    CopyState? Get(BaseItem copy);

    /// <summary>
    /// Writes the synced fields of a copy's watch state.
    /// </summary>
    /// <param name="copy">A copy of the set.</param>
    /// <param name="state">The new watch state; its runtime is not written.</param>
    void Set(BaseItem copy, CopyState state);
}
