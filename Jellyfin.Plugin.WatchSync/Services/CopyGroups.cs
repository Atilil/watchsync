using System.Collections.Generic;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>The outcome of grouping: groups of 2+ copies, and the ambiguous copies.</summary>
/// <typeparam name="T">The copy type.</typeparam>
/// <param name="Groups">The copies of each group, in input order.</param>
/// <param name="Ambiguous">Copies that belong to no group, in input order.</param>
public sealed record CopyGroups<T>(IReadOnlyList<IReadOnlyList<T>> Groups, IReadOnlyList<AmbiguousCopy<T>> Ambiguous);
