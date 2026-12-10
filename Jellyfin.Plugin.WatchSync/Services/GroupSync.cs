using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.WatchSync.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Applies the merge rule, or a reset, to one group of copies for one user; shared by live and full sync.
/// </summary>
public class GroupSync
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GroupSync"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="userDataManager">Jellyfin user data manager.</param>
    /// <param name="logger">Logger of the calling sync.</param>
    public GroupSync(ILibraryManager libraryManager, IUserDataManager userDataManager, ILogger logger)
    {
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
        _logger = logger;
    }

    /// <summary>
    /// The fields the administrator chose to sync.
    /// </summary>
    /// <param name="config">Plugin configuration.</param>
    /// <returns>The merge fields matching the configuration.</returns>
    public static SyncedFields SyncedFieldsFrom(PluginConfiguration config) => new(
        config.SyncWatchedStatus,
        config.SyncPlaybackPosition,
        config.SyncPlayCount,
        config.SyncLastPlayedDate);

    /// <summary>
    /// Merges the group's watch state and writes only the copies whose state changed.
    /// </summary>
    /// <param name="user">The user whose watch state is synced.</param>
    /// <param name="group">The copies of one movie or episode.</param>
    /// <param name="fields">Fields the merge may change.</param>
    /// <param name="batch">User data already read for these copies; read in one batch when null.</param>
    /// <param name="changed">The copy whose change triggered the sync, if known.</param>
    /// <returns>The number of copies written.</returns>
    public int Apply(
        User user,
        IReadOnlyList<BaseItem> group,
        SyncedFields fields,
        IReadOnlyDictionary<Guid, UserItemData>? batch = null,
        BaseItem? changed = null)
    {
        var index = changed is null ? -1 : group.ToList().FindIndex(item => item.Id == changed.Id);
        return Write(user, group, batch, current => UserDataMerge.Merge(current, fields, index < 0 ? null : index));
    }

    /// <summary>
    /// Clears the group's synced fields and writes only the copies whose state changed.
    /// </summary>
    /// <param name="user">The user whose watch state is reset.</param>
    /// <param name="group">The copies of one movie or episode.</param>
    /// <param name="fields">Fields the reset may clear.</param>
    /// <returns>The number of copies written.</returns>
    public int Reset(User user, IReadOnlyList<BaseItem> group, SyncedFields fields)
        => Write(user, group, null, current => UserDataMerge.Reset(current, fields));

    private int Write(
        User user,
        IReadOnlyList<BaseItem> group,
        IReadOnlyDictionary<Guid, UserItemData>? batch,
        Func<IReadOnlyList<CopyState>, IReadOnlyList<CopyState>> rule)
    {
        batch ??= _userDataManager.GetUserDataBatch(group, user);
        var data = group
            .Select(item => batch.TryGetValue(item.Id, out var d) ? d : _userDataManager.GetUserData(user, item))
            .ToList();
        if (data.Any(d => d is null))
        {
            return 0;
        }

        var current = group
            .Select((item, i) => new CopyState(data[i]!.Played, data[i]!.PlayCount, data[i]!.PlaybackPositionTicks, data[i]!.LastPlayedDate, item.RunTimeTicks))
            .ToList();
        var merged = rule(current);

        var updated = 0;
        for (var i = 0; i < group.Count; i++)
        {
            if (merged[i] == current[i])
            {
                continue;
            }

            var target = data[i]!;
            target.Played = merged[i].Played;
            target.PlayCount = merged[i].PlayCount;
            target.PlaybackPositionTicks = merged[i].PositionTicks;
            target.LastPlayedDate = merged[i].LastPlayedDate;

            // Query results are fresh copies. SaveUserData only refreshes the instance it is
            // given, and item pages read the cached one: save through the cached instance.
            var item = _libraryManager.GetItemById(group[i].Id) ?? group[i];
            SyncGuard.Run(() =>
                _userDataManager.SaveUserData(user, item, target, UserDataSaveReason.UpdateUserData, CancellationToken.None));
            updated++;

            _logger.LogInformation(
                "{ItemName} updated for {UserName} (Played: {Played}, Position: {Position})",
                item.Name,
                user.Username,
                target.Played,
                target.PlaybackPositionTicks);
        }

        return updated;
    }
}
