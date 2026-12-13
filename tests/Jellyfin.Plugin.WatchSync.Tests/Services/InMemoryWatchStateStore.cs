using System;
using System.Collections.Generic;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.WatchSync.Services;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

// One user only: the store ignores the user it is asked for.
internal sealed class InMemoryWatchStateStore : IWatchStateStore, IWatchStates
{
    private readonly Dictionary<Guid, CopyState> _states = [];
    private readonly HashSet<Guid> _unreadable = [];

    public List<Write> Writes { get; } = [];

    public void Store(BaseItem copy, CopyState state) => _states[copy.Id] = state;

    public void MarkUnreadable(BaseItem copy) => _unreadable.Add(copy.Id);

    public CopyState StateOf(BaseItem copy) => _states[copy.Id];

    public IWatchStates ForUser(User user, IReadOnlyList<BaseItem> copies) => this;

    public CopyState? Get(BaseItem copy)
        => _unreadable.Contains(copy.Id) ? null : _states.GetValueOrDefault(copy.Id);

    public void Set(BaseItem copy, CopyState state)
    {
        Writes.Add(new Write(copy.Id, SyncGuard.IsWriting));
        _states[copy.Id] = state;
    }

    public sealed record Write(Guid ItemId, bool FlaggedAsWatchSyncWrite);
}
