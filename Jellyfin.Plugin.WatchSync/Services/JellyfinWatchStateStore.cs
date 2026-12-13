using System;
using System.Collections.Generic;
using System.Threading;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Watch state stored in Jellyfin's user data.
/// </summary>
public class JellyfinWatchStateStore : IWatchStateStore
{
    private readonly ILibraryManager _libraryManager;
    private readonly IUserDataManager _userDataManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="JellyfinWatchStateStore"/> class.
    /// </summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="userDataManager">Jellyfin user data manager.</param>
    public JellyfinWatchStateStore(ILibraryManager libraryManager, IUserDataManager userDataManager)
    {
        _libraryManager = libraryManager;
        _userDataManager = userDataManager;
    }

    /// <inheritdoc />
    public IWatchStates ForUser(User user, IReadOnlyList<BaseItem> copies)
    {
        var batch = copies.Count > 0
            ? _userDataManager.GetUserDataBatch(copies, user)
            : new Dictionary<Guid, UserItemData>();
        return new JellyfinWatchStates(this, user, batch);
    }

    private sealed class JellyfinWatchStates : IWatchStates
    {
        private readonly JellyfinWatchStateStore _store;
        private readonly User _user;
        private readonly IReadOnlyDictionary<Guid, UserItemData> _batch;
        private readonly Dictionary<Guid, UserItemData?> _read = [];

        public JellyfinWatchStates(JellyfinWatchStateStore store, User user, IReadOnlyDictionary<Guid, UserItemData> batch)
        {
            _store = store;
            _user = user;
            _batch = batch;
        }

        public CopyState? Get(BaseItem copy)
        {
            var data = Read(copy);
            return data is null
                ? null
                : new CopyState(data.Played, data.PlayCount, data.PlaybackPositionTicks, data.LastPlayedDate, copy.RunTimeTicks);
        }

        public void Set(BaseItem copy, CopyState state)
        {
            var target = Read(copy) ?? throw new InvalidOperationException($"User data of {copy.Id} cannot be read");
            target.Played = state.Played;
            target.PlayCount = state.PlayCount;
            target.PlaybackPositionTicks = state.PositionTicks;
            target.LastPlayedDate = state.LastPlayedDate;

            // Query results are fresh copies. SaveUserData only refreshes the instance it is
            // given, and item pages read the cached one: save through the cached instance.
            var item = _store._libraryManager.GetItemById(copy.Id) ?? copy;
            _store._userDataManager.SaveUserData(_user, item, target, UserDataSaveReason.UpdateUserData, CancellationToken.None);
        }

        // Set writes onto the instance that Get read, so that the user data fields outside
        // CopyState (rating, favorite, audio and subtitle streams) are saved unchanged.
        private UserItemData? Read(BaseItem copy)
        {
            if (!_read.TryGetValue(copy.Id, out var data))
            {
                data = _batch.TryGetValue(copy.Id, out var batched) ? batched : _store._userDataManager.GetUserData(_user, copy);
                _read[copy.Id] = data;
            }

            return data;
        }
    }
}
