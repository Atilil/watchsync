using System;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Watch state of one copy, free of Jellyfin types so the merge can be unit-tested.
/// </summary>
/// <param name="Played">Whether the copy is marked played.</param>
/// <param name="PlayCount">How many times it was played.</param>
/// <param name="PositionTicks">Resume position.</param>
/// <param name="LastPlayedDate">When it was last played.</param>
/// <param name="RuntimeTicks">Duration of this copy, used to carry the resume position across copies.</param>
public sealed record CopyState(bool Played, int PlayCount, long PositionTicks, DateTime? LastPlayedDate, long? RuntimeTicks);
