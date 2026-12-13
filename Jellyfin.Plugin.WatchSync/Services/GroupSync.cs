using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Applies the merge rule, or a reset, to one group of copies for one user; shared by live and full sync.
/// </summary>
public class GroupSync
{
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GroupSync"/> class.
    /// </summary>
    /// <param name="logger">Logger of the calling sync.</param>
    public GroupSync(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Merges the group's watch state and writes only the copies whose state changed.
    /// </summary>
    /// <param name="states">Watch state of the group's copies for the synced user.</param>
    /// <param name="userName">Name of the synced user, for the log.</param>
    /// <param name="group">The copies of one movie or episode.</param>
    /// <param name="fields">Fields the merge may change.</param>
    /// <param name="changed">The copy whose change triggered the sync, if known.</param>
    /// <returns>The number of copies written.</returns>
    public int Apply(
        IWatchStates states,
        string userName,
        IReadOnlyList<BaseItem> group,
        SyncedFields fields,
        BaseItem? changed = null)
    {
        var index = changed is null ? -1 : group.ToList().FindIndex(item => item.Id == changed.Id);
        return Write(states, userName, group, current => UserDataMerge.Merge(current, fields, index < 0 ? null : index));
    }

    /// <summary>
    /// Clears the group's synced fields and writes only the copies whose state changed.
    /// </summary>
    /// <param name="states">Watch state of the group's copies for the synced user.</param>
    /// <param name="userName">Name of the synced user, for the log.</param>
    /// <param name="group">The copies of one movie or episode.</param>
    /// <param name="fields">Fields the reset may clear.</param>
    /// <returns>The number of copies written.</returns>
    public int Reset(IWatchStates states, string userName, IReadOnlyList<BaseItem> group, SyncedFields fields)
        => Write(states, userName, group, current => UserDataMerge.Reset(current, fields));

    private int Write(
        IWatchStates states,
        string userName,
        IReadOnlyList<BaseItem> group,
        Func<IReadOnlyList<CopyState>, IReadOnlyList<CopyState>> rule)
    {
        var read = group.Select(states.Get).ToList();
        if (read.Any(state => state is null))
        {
            return 0;
        }

        var current = read.Select(state => state!).ToList();
        var merged = rule(current);

        var updated = 0;
        for (var i = 0; i < group.Count; i++)
        {
            if (merged[i] == current[i])
            {
                continue;
            }

            var copy = group[i];
            var state = merged[i];
            SyncGuard.Run(() => states.Set(copy, state));
            updated++;

            _logger.LogInformation(
                "{ItemName} updated for {UserName} (Played: {Played}, Position: {Position})",
                copy.Name,
                userName,
                state.Played,
                state.PositionTicks);
        }

        return updated;
    }
}
