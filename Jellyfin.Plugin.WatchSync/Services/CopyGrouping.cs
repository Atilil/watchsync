using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>A copy left out of every group, with the copies it conflicts through.</summary>
/// <param name="Index">Position of the ambiguous copy in the input.</param>
/// <param name="ConflictingWith">Positions of the copies that disagree with each other and that this copy links.</param>
public sealed record AmbiguousCopy(int Index, IReadOnlyList<int> ConflictingWith);

/// <summary>The outcome of grouping: groups of 2+ copies, and the ambiguous copies.</summary>
/// <param name="Groups">Positions of the copies of each group, ascending.</param>
/// <param name="Ambiguous">Copies that belong to no group, ascending by position.</param>
public sealed record CopyGroups(IReadOnlyList<IReadOnlyList<int>> Groups, IReadOnlyList<AmbiguousCopy> Ambiguous);

/// <summary>
/// Builds the groups of copies whose watch state is synced. Copies are linked when they satisfy
/// <see cref="MediaIdentity.AreSame"/>; a set of linked copies is a group unless two of its copies
/// <see cref="MediaIdentity.Disagree"/>. In that case, the copies that link the two sides are
/// ambiguous and set aside, and what remains is grouped again.
/// </summary>
public static class CopyGrouping
{
    /// <summary>
    /// Groups the copies.
    /// </summary>
    /// <param name="copies">Every copy to consider.</param>
    /// <param name="movieProviders">Providers that identify a movie; defaults to <see cref="MediaIdentity.DefaultMovieProviders"/>.</param>
    /// <param name="seriesProviders">Providers that identify a series; defaults to <see cref="MediaIdentity.DefaultSeriesProviders"/>.</param>
    /// <param name="useTitleYearFallback">Link movies by title + year when their ids cannot decide.</param>
    /// <returns>The groups of two or more copies, and the ambiguous copies.</returns>
    public static CopyGroups Build(
        IReadOnlyList<MediaFacts> copies,
        IReadOnlyList<string>? movieProviders = null,
        IReadOnlyList<string>? seriesProviders = null,
        bool useTitleYearFallback = false)
    {
        var links = FindLinks(copies, movieProviders, seriesProviders, useTitleYearFallback);
        var ambiguousSides = new SortedDictionary<int, SortedSet<int>>();

        // Setting copies aside splits their set, so repeat until no set holds a disagreement.
        bool changed;
        do
        {
            changed = false;
            foreach (var set in ConnectedSets(links, ambiguousSides.Keys.ToHashSet()))
            {
                var pairs = DisagreeingPairs(set, copies, movieProviders, seriesProviders);
                if (pairs.Count == 0)
                {
                    continue;
                }

                // Prefer the copies linked to both sides; only a long chain has none, and then every
                // copy reaching both sides without going through the other one is set aside.
                var middles = pairs
                    .SelectMany(p => set.Where(c => links[c].Contains(p.X) && links[c].Contains(p.Y)).Select(c => (Copy: c, p.X, p.Y)))
                    .ToList();
                if (middles.Count == 0)
                {
                    var setAside = ambiguousSides.Keys.ToHashSet();
                    middles = pairs
                        .SelectMany(p => Reachable(links, p.X, setAside.Append(p.Y).ToHashSet())
                            .Intersect(Reachable(links, p.Y, setAside.Append(p.X).ToHashSet()))
                            .Where(c => c != p.X && c != p.Y)
                            .Select(c => (Copy: c, p.X, p.Y)))
                        .ToList();
                }

                foreach (var (copy, x, y) in middles)
                {
                    if (!ambiguousSides.TryGetValue(copy, out var sides))
                    {
                        sides = new SortedSet<int>();
                        ambiguousSides[copy] = sides;
                    }

                    sides.Add(x);
                    sides.Add(y);
                    changed = true;
                }
            }
        }
        while (changed);

        var groups = ConnectedSets(links, ambiguousSides.Keys.ToHashSet())
            .Where(set => set.Count > 1)
            .ToList<IReadOnlyList<int>>();
        var ambiguous = ambiguousSides
            .Select(c => new AmbiguousCopy(c.Key, c.Value.ToList()))
            .ToList();
        return new CopyGroups(groups, ambiguous);
    }

    private static List<(int X, int Y)> DisagreeingPairs(
        List<int> set,
        IReadOnlyList<MediaFacts> copies,
        IReadOnlyList<string>? movieProviders,
        IReadOnlyList<string>? seriesProviders)
    {
        var pairs = new List<(int X, int Y)>();
        for (var i = 0; i < set.Count; i++)
        {
            for (var j = i + 1; j < set.Count; j++)
            {
                if (MediaIdentity.Disagree(copies[set[i]], copies[set[j]], movieProviders, seriesProviders))
                {
                    pairs.Add((set[i], set[j]));
                }
            }
        }

        return pairs;
    }

    /// <summary>
    /// For each copy, the copies that satisfy the identity with it. Only copies sharing an
    /// identity key are compared: copies that satisfy the identity always share one.
    /// </summary>
    private static List<HashSet<int>> FindLinks(
        IReadOnlyList<MediaFacts> copies,
        IReadOnlyList<string>? movieProviders,
        IReadOnlyList<string>? seriesProviders,
        bool useTitleYearFallback)
    {
        var buckets = new Dictionary<string, List<int>>();
        for (var i = 0; i < copies.Count; i++)
        {
            foreach (var key in MediaIdentity.GetKeys(copies[i], movieProviders, seriesProviders, useTitleYearFallback))
            {
                if (!buckets.TryGetValue(key, out var bucket))
                {
                    bucket = new List<int>();
                    buckets[key] = bucket;
                }

                bucket.Add(i);
            }
        }

        var links = copies.Select(_ => new HashSet<int>()).ToList();
        foreach (var bucket in buckets.Values.Where(b => b.Count > 1))
        {
            for (var x = 0; x < bucket.Count; x++)
            {
                for (var y = x + 1; y < bucket.Count; y++)
                {
                    var (a, b) = (bucket[x], bucket[y]);
                    if (!links[a].Contains(b)
                        && MediaIdentity.AreSame(copies[a], copies[b], movieProviders, seriesProviders, useTitleYearFallback))
                    {
                        links[a].Add(b);
                        links[b].Add(a);
                    }
                }
            }
        }

        return links;
    }

    /// <summary>The sets of linked copies, skipping the excluded ones; each set sorted.</summary>
    private static List<List<int>> ConnectedSets(List<HashSet<int>> links, HashSet<int> excluded)
    {
        var sets = new List<List<int>>();
        var seen = new HashSet<int>(excluded);
        for (var start = 0; start < links.Count; start++)
        {
            if (seen.Contains(start))
            {
                continue;
            }

            var set = Reachable(links, start, seen).ToList();
            seen.UnionWith(set);
            set.Sort();
            sets.Add(set);
        }

        return sets;
    }

    /// <summary>The copies reachable from <paramref name="start"/> without entering <paramref name="avoid"/>.</summary>
    private static HashSet<int> Reachable(List<HashSet<int>> links, int start, IReadOnlySet<int> avoid)
    {
        var reached = new HashSet<int> { start };
        var stack = new Stack<int>([start]);
        while (stack.TryPop(out var copy))
        {
            foreach (var next in links[copy].Where(n => !avoid.Contains(n) && reached.Add(n)))
            {
                stack.Push(next);
            }
        }

        return reached;
    }
}
