using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Listens for user data changes and syncs the group of copies of the changed media.
/// </summary>
public class WatchSyncService : IHostedService
{
    /// <summary>
    /// Changes worth propagating: end of playback (including sessions that went silent),
    /// played/unplayed toggles (UI or API), and user data written by external tools.
    /// Playback progress (every ~10 s) and ratings are ignored.
    /// </summary>
    private static readonly HashSet<UserDataSaveReason> SyncReasons =
    [
        UserDataSaveReason.PlaybackFinished,
        UserDataSaveReason.TogglePlayed,
        UserDataSaveReason.UpdateUserData
    ];

    private readonly IUserDataManager _userDataManager;
    private readonly IUserManager _userManager;
    private readonly IGroupFinder _groupFinder;
    private readonly IWatchStateStore _watchStates;
    private readonly GroupSync _groupSync;
    private readonly ILogger<WatchSyncService> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchSyncService"/> class.
    /// </summary>
    /// <param name="userDataManager">Jellyfin user data manager.</param>
    /// <param name="userManager">Jellyfin user manager.</param>
    /// <param name="groupFinder">Finds the group of copies of a changed item.</param>
    /// <param name="watchStates">Reads and writes the watch state of the copies.</param>
    /// <param name="logger">Logger.</param>
    public WatchSyncService(
        IUserDataManager userDataManager,
        IUserManager userManager,
        IGroupFinder groupFinder,
        IWatchStateStore watchStates,
        ILogger<WatchSyncService> logger)
    {
        _userDataManager = userDataManager;
        _userManager = userManager;
        _groupFinder = groupFinder;
        _watchStates = watchStates;
        _groupSync = new GroupSync(logger);
        _logger = logger;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("WatchSync started");
        _userDataManager.UserDataSaved += OnUserDataSaved;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("WatchSync stopped");
        _userDataManager.UserDataSaved -= OnUserDataSaved;
        return Task.CompletedTask;
    }

    private void OnUserDataSaved(object? sender, UserDataSaveEventArgs e)
    {
        try
        {
            ProcessUserDataSaved(e);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing UserDataSaved event");
        }
    }

    private void ProcessUserDataSaved(UserDataSaveEventArgs e)
    {
        if (SyncGuard.IsWriting || !SyncReasons.Contains(e.SaveReason))
        {
            return;
        }

        var config = Plugin.Instance?.Configuration;
        if (config is null)
        {
            return;
        }

        var settings = SyncSettings.From(config);
        if (!settings.Enabled || e.Item is null || e.UserId == Guid.Empty)
        {
            return;
        }

        if (settings.IsExcluded(e.UserId))
        {
            return;
        }

        var user = _userManager.GetUserById(e.UserId);
        if (user is null)
        {
            return;
        }

        var group = _groupFinder.FindGroup(e.Item, settings);
        if (group.Count == 0)
        {
            return;
        }

        // Marking a copy as not played (TogglePlayed to not played) is Jellyfin's MarkUnplayed, which
        // wipes the play count, position and last played date. Merging would bring them back from the
        // other copies: reset the group instead. Only this event proves a reset: a never-watched item
        // looks the same. With the played state not synced, the unmark concerns this copy alone: merge,
        // so it gets the group's play count and date back and the other copies stay as they are.
        var fields = settings.Fields;
        var isReset = fields.Played
            && e.SaveReason == UserDataSaveReason.TogglePlayed
            && e.UserData is { Played: false };

        _logger.LogInformation(
            "{Reason}: {Operation} {ItemName} and {Count} other copy(ies)",
            e.SaveReason,
            isReset ? "resetting" : "syncing",
            e.Item.Name,
            group.Count - 1);
        try
        {
            var states = _watchStates.ForUser(user, group);
            if (isReset)
            {
                _groupSync.Reset(states, user.Username, group, fields);
            }
            else
            {
                _groupSync.Apply(states, user.Username, group, fields, changed: e.Item);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error syncing the copies of {ItemName}", e.Item.Name);
        }
    }
}
