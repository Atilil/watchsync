using System.Collections.Generic;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>A copy left out of every group, with the copies it conflicts through.</summary>
/// <typeparam name="T">The copy type.</typeparam>
/// <param name="Copy">The ambiguous copy.</param>
/// <param name="ConflictingWith">The copies that disagree with each other and that this copy links, in input order.</param>
public sealed record AmbiguousCopy<T>(T Copy, IReadOnlyList<T> ConflictingWith);
