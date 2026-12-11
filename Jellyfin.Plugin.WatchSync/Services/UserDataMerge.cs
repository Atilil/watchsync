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
    /// <param name="changed">Index of the copy whose change triggered the merge, if known.</param>
    /// <returns>The state each copy should have.</returns>
    public static IReadOnlyList<CopyState> Merge(IReadOnlyList<CopyState> copies, SyncedFields? fields = null, int? changed = null)
    {
        fields ??= new SyncedFields();

        var played = copies.Any(c => c.Played);
        var playCount = copies.Max(c => c.PlayCount);
        var lastPlayed = copies.Max(c => c.LastPlayedDate);

        // Resume point: the most recently played copy's, played or not (a rewatch keeps a played copy's
        // resume point), even at 0: finishing a copy clears it everywhere. Equal dates are common, as the
        // date is synced and marking a copy played keeps it: the changed copy wins, then the furthest
        // position, so a never-played copy does not clear one written without a date.
        var byResumePriority = copies
            .Select((c, i) => (Copy: c, Index: i))
            .OrderByDescending(c => c.Copy.LastPlayedDate ?? DateTime.MinValue)
            .ThenByDescending(c => c.Index == changed)
            .ThenByDescending(c => c.Copy.PositionTicks);

        // Stryker disable once Linq : FirstOrDefault differs only on no copy, and the Max over PlayCount above already throws then.
        var resumeSource = byResumePriority.First().Copy;

        return copies.Select(copy => copy with
        {
            Played = fields.Played ? played : copy.Played,
            PlayCount = fields.PlayCount ? playCount : copy.PlayCount,
            LastPlayedDate = fields.LastPlayedDate ? lastPlayed : copy.LastPlayedDate,
            PositionTicks = fields.Position ? Position(copy, resumeSource) : copy.PositionTicks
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

    private static long Position(CopyState copy, CopyState resumeSource)
    {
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
