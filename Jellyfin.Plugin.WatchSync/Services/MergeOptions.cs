namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// The synced fields: which fields a merge or a reset may change; the others keep each copy's own value.
/// </summary>
/// <param name="Played">Sync the played flag.</param>
/// <param name="Position">Sync the resume position.</param>
/// <param name="PlayCount">Sync the play count.</param>
/// <param name="LastPlayedDate">Sync the last played date.</param>
public sealed record MergeOptions(bool Played = true, bool Position = true, bool PlayCount = true, bool LastPlayedDate = true);
