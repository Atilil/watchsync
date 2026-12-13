using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.WatchSync.Configuration;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// The configuration as one sync sees it: read once when the sync starts, then passed down,
/// so every step of that sync applies the same settings.
/// </summary>
/// <param name="Enabled">Whether the administrator enabled the plugin.</param>
/// <param name="Identity">The settings that decide the identity.</param>
/// <param name="Fields">The synced fields.</param>
/// <param name="ExcludedLibraryIds">Ids of the libraries whose items are never copies.</param>
/// <param name="ExcludedUserIds">Ids of the users whose watch state is never synced.</param>
public sealed record SyncSettings(
    bool Enabled,
    IdentitySettings Identity,
    SyncedFields Fields,
    IReadOnlyCollection<string> ExcludedLibraryIds,
    IReadOnlyCollection<string> ExcludedUserIds)
{
    /// <summary>
    /// Gets a reader skipping the excluded libraries.
    /// </summary>
    public CopyReader Reader => new(ExcludedLibraryIds);

    /// <summary>
    /// The settings the administrator chose.
    /// </summary>
    /// <param name="config">Plugin configuration.</param>
    /// <returns>The settings matching the configuration.</returns>
    public static SyncSettings From(PluginConfiguration config) => new(
        config.IsEnabled,
        IdentitySettings.From(config),
        new SyncedFields(
            config.SyncWatchedStatus,
            config.SyncPlaybackPosition,
            config.SyncPlayCount,
            config.SyncLastPlayedDate),
        config.ExcludedLibraryIds ?? new List<string>(),
        config.ExcludedUserIds);

    /// <summary>
    /// Whether the administrator excluded the user from the sync.
    /// </summary>
    /// <param name="userId">The user id.</param>
    /// <returns>True when the user's watch state must not be synced.</returns>
    public bool IsExcluded(Guid userId) => ExcludedUserIds.Contains(userId.ToString());
}
