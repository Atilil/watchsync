using System;
using Jellyfin.Plugin.WatchSync.Services;
using MediaBrowser.Controller.Entities.Movies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.WatchSync.Tests.Services;

public class GroupSyncTests
{
    private static readonly DateTime March3 = new(2026, 3, 3, 0, 0, 0, DateTimeKind.Utc);

    private static readonly CopyState Watched = new(true, 2, 0, March3, 100);
    private static readonly CopyState Blank = new(false, 0, 0, null, 100);

    private readonly Movie _hd = Copy("aaaaaaaa-0000-0000-0000-000000000001", "Heat");
    private readonly Movie _uhd = Copy("aaaaaaaa-0000-0000-0000-000000000002", "Heat 4K");
    private readonly Movie _remux = Copy("aaaaaaaa-0000-0000-0000-000000000003", "Heat Remux");
    private readonly InMemoryWatchStateStore _store = new();
    private readonly GroupSync _sync = new(NullLogger.Instance);

    // Guards against rewriting unchanged copies: each write raises UserDataSaved and hits the database.
    [Fact]
    public void Apply_WritesOnlyTheCopiesWhoseStateChanged()
    {
        _store.Store(_hd, Watched);
        _store.Store(_uhd, Blank);
        _store.Store(_remux, Watched);

        var written = _sync.Apply(_store, "alice", [_hd, _uhd, _remux], new SyncedFields());

        Assert.Equal(1, written);
        Assert.Equal([_uhd.Id], _store.Writes.ConvertAll(w => w.ItemId));
        Assert.Equal(Watched, _store.StateOf(_uhd));
    }

    // Guards against a reset rewriting copies that are already not played.
    [Fact]
    public void Reset_WritesOnlyTheCopiesWhoseStateChanged()
    {
        _store.Store(_hd, Watched);
        _store.Store(_uhd, Blank);

        var written = _sync.Reset(_store, "alice", [_hd, _uhd], new SyncedFields());

        Assert.Equal(1, written);
        Assert.Equal([_hd.Id], _store.Writes.ConvertAll(w => w.ItemId));
        Assert.Equal(Blank, _store.StateOf(_hd));
    }

    // Guards the live sync against looping: a write made outside SyncGuard.Run would be synced again.
    [Fact]
    public void Apply_FlagsEachWriteAsAWatchSyncWrite()
    {
        _store.Store(_hd, Watched);
        _store.Store(_uhd, Blank);
        _store.Store(_remux, Blank);

        _sync.Apply(_store, "alice", [_hd, _uhd, _remux], new SyncedFields());

        Assert.Equal(2, _store.Writes.Count);
        Assert.All(_store.Writes, w => Assert.True(w.FlaggedAsWatchSyncWrite));
        Assert.False(SyncGuard.IsWriting);
    }

    // Guards against merging without a copy's history: the other copies would lose it.
    [Fact]
    public void Apply_WithAnUnreadableCopy_LeavesTheGroupUntouched()
    {
        _store.Store(_hd, Watched);
        _store.Store(_uhd, Blank);
        _store.MarkUnreadable(_remux);

        var written = _sync.Apply(_store, "alice", [_hd, _uhd, _remux], new SyncedFields());

        Assert.Equal(0, written);
        Assert.Empty(_store.Writes);
        Assert.Equal(Blank, _store.StateOf(_uhd));
    }

    // Guards the reset path, which shares the read with the merge.
    [Fact]
    public void Reset_WithAnUnreadableCopy_LeavesTheGroupUntouched()
    {
        _store.Store(_hd, Watched);
        _store.MarkUnreadable(_uhd);

        var written = _sync.Reset(_store, "alice", [_hd, _uhd], new SyncedFields());

        Assert.Equal(0, written);
        Assert.Empty(_store.Writes);
        Assert.Equal(Watched, _store.StateOf(_hd));
    }

    private static Movie Copy(string id, string name) => new() { Id = Guid.Parse(id), Name = name, RunTimeTicks = 100 };
}
