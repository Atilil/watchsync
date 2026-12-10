using System.Collections.Generic;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>A copy left out of every group, with the copies it conflicts through.</summary>
/// <param name="Index">Position of the ambiguous copy in the input.</param>
/// <param name="ConflictingWith">Positions of the copies that disagree with each other and that this copy links.</param>
public sealed record AmbiguousCopy(int Index, IReadOnlyList<int> ConflictingWith);
