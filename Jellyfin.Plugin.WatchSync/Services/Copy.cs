using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// A copy as both syncs read it: the library item, with the facts the identity compares.
/// </summary>
/// <param name="Item">The library item.</param>
/// <param name="Facts">The item's facts.</param>
public sealed record Copy(BaseItem Item, MediaFacts Facts)
{
    /// <summary>
    /// Describes the copies an ambiguous copy conflicts through, for the log.
    /// </summary>
    /// <param name="copies">The copies given to the grouping.</param>
    /// <param name="ambiguous">An ambiguous copy found in <paramref name="copies"/>.</param>
    /// <returns>Each conflicting copy as "Name (Id) ids", separated by "; ".</returns>
    public static string DescribeConflicts(IReadOnlyList<Copy> copies, AmbiguousCopy ambiguous)
        => string.Join("; ", ambiguous.ConflictingWith.Select(i => copies[i].Describe()));

    private string Describe() => $"{Item.Name} ({Item.Id}) {Facts.Describe()}";
}
