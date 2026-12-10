using System.Collections.Generic;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>The outcome of grouping: groups of 2+ copies, and the ambiguous copies.</summary>
/// <param name="Groups">Positions of the copies of each group, ascending.</param>
/// <param name="Ambiguous">Copies that belong to no group, ascending by position.</param>
public sealed record CopyGroups(IReadOnlyList<IReadOnlyList<int>> Groups, IReadOnlyList<AmbiguousCopy> Ambiguous);
