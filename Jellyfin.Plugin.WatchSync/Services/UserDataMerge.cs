using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Combines the watch state of several copies of the same content (used by live and full sync).
/// The merge rule never loses history: played if any copy is played, highest play count, latest
/// date, and the resume position of the most recently played copy, scaled to each copy's runtime.
/// A reset is the only exception: it clears the synced fields of every copy.
/// </summary>
public static class UserDataMerge
{
    /// <summary>
    /// Computes the merged state of each copy, in the same order as <paramref name="copies"/>.
    /// </summary>
    /// <param name="copies">The current state of every copy.</param>
    /// <param name="fields">Fields allowed to change.</param>
    /// <returns>The state each copy should have.</returns>
    public static IReadOnlyList<CopyState> Merge(IReadOnlyList<CopyState> copies, SyncedFields? fields = null)
    {
        fields ??= new SyncedFields();

        var played = copies.Any(c => c.Played);
        var playCount = copies.Max(c => c.PlayCount);
        var lastPlayed = copies.Max(c => c.LastPlayedDate);

        // Resume point: the most recently played unplayed copy, even at 0 (Jellyfin clears the position
        // of a playback stopped near the start). Among equal dates, typically none, the furthest
        // position wins, so a never-played copy does not clear one written without a date.
        var resumeSource = copies
            .Where(c => !c.Played)
            .OrderByDescending(c => c.LastPlayedDate ?? DateTime.MinValue)
            .ThenByDescending(c => c.PositionTicks)
            .FirstOrDefault();

        return copies.Select(copy =>
        {
            // A played copy has no resume point; with played state not synced, that is this copy's own state.
            var copyPlayed = fields.Played ? played : copy.Played;
            return copy with
            {
                Played = copyPlayed,
                PlayCount = fields.PlayCount ? playCount : copy.PlayCount,
                LastPlayedDate = fields.LastPlayedDate ? lastPlayed : copy.LastPlayedDate,
                PositionTicks = fields.Position ? Position(copy, resumeSource, copyPlayed) : copy.PositionTicks
            };
        }).ToList();
    }

    /// <summary>
    /// Clears the synced fields of every copy, in the same order as <paramref name="copies"/>.
    /// Mirrors Jellyfin's "mark as not played"; disabled fields keep each copy's own value.
    /// </summary>
    /// <param name="copies">The current state of every copy.</param>
    /// <param name="fields">Fields allowed to change.</param>
    /// <returns>The state each copy should have.</returns>
    public static IReadOnlyList<CopyState> Reset(IReadOnlyList<CopyState> copies, SyncedFields? fields = null)
    {
        fields ??= new SyncedFields();

        return copies.Select(copy => copy with
        {
            Played = fields.Played ? false : copy.Played,
            PlayCount = fields.PlayCount ? 0 : copy.PlayCount,
            LastPlayedDate = fields.LastPlayedDate ? null : copy.LastPlayedDate,
            PositionTicks = fields.Position ? 0 : copy.PositionTicks
        }).ToList();
    }

    private static long Position(CopyState copy, CopyState? resumeSource, bool copyPlayed)
    {
        if (copyPlayed || resumeSource is null)
        {
            return 0;
        }

        if (ReferenceEquals(copy, resumeSource))
        {
            return copy.PositionTicks;
        }

        // Different encodes of the same content can differ in length: keep the same percentage.
        if (resumeSource.RuntimeTicks > 0 && copy.RuntimeTicks > 0)
        {
            return (long)((double)resumeSource.PositionTicks / resumeSource.RuntimeTicks.Value * copy.RuntimeTicks.Value);
        }

        return resumeSource.PositionTicks;
    }
}
