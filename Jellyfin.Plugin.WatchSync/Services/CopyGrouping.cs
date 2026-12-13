using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.WatchSync.Services;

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
    /// <typeparam name="T">The copy type; copies are told apart by their place in <paramref name="copies"/>, never by equality.</typeparam>
    /// <param name="copies">Every copy to consider.</param>
    /// <param name="factsOf">The facts the identity compares for a copy.</param>
    /// <param name="settings">Settings of the identity that links copies; defaults to <see cref="IdentitySettings.Default"/>.</param>
    /// <returns>The groups of two or more copies, and the ambiguous copies, both in the order of <paramref name="copies"/>.</returns>
    public static CopyGroups<T> Build<T>(IReadOnlyList<T> copies, Func<T, MediaFacts> factsOf, IdentitySettings? settings = null)
    {
        var (groups, ambiguousSides) = GroupPositions(copies.Select(factsOf).ToList(), settings ?? IdentitySettings.Default);
        return new CopyGroups<T>(
            groups.Select(set => set.Select(i => copies[i]).ToList()).ToList<IReadOnlyList<T>>(),
            ambiguousSides.Select(c => new AmbiguousCopy<T>(copies[c.Key], c.Value.Select(i => copies[i]).ToList())).ToList());
    }

    /// <summary>
    /// Groups the copies by their position in <paramref name="copies"/>.
    /// </summary>
    /// <returns>The groups of two or more copies, each sorted, and each ambiguous copy with the sides it links.</returns>
    private static (List<List<int>> Groups, SortedDictionary<int, SortedSet<int>> AmbiguousSides) GroupPositions(
        IReadOnlyList<MediaFacts> copies,
        IdentitySettings settings)
    {
        var links = FindLinks(copies, settings);
        var ambiguousSides = new SortedDictionary<int, SortedSet<int>>();

        // Setting copies aside splits their set, so repeat until no set holds a disagreement.
        bool changed;
        do
        {
            changed = false;
            foreach (var set in ConnectedSets(links, ambiguousSides.Keys.ToHashSet()))
            {
                var disagreements = Disagreements(set, copies, settings);
                // Stryker disable once Block,Statement : without the continue, an empty disagreement list yields no
                // ambiguous copy in either search below, so nothing is set aside and the result is the same.
                if (disagreements.Count == 0)
                {
                    continue;
                }

                // Prefer the copies linked to both sides; only a long chain has none, and then every
                // copy reaching both sides without going through the other one is set aside.
                var ambiguousCopies = disagreements
                    .SelectMany(d => set.Where(c => links[c].Contains(d.SideA) && links[c].Contains(d.SideB)).Select(c => (Copy: c, d.SideA, d.SideB)))
                    .ToList();
                if (ambiguousCopies.Count == 0)
                {
                    var setAside = ambiguousSides.Keys.ToHashSet();
                    ambiguousCopies = disagreements
                        .SelectMany(d => Reachable(links, d.SideA, new HashSet<int>(setAside) { d.SideB })
                            .Intersect(Reachable(links, d.SideB, new HashSet<int>(setAside) { d.SideA }))
                            .Select(c => (Copy: c, d.SideA, d.SideB)))
                        .ToList();
                }

                foreach (var (copy, sideA, sideB) in ambiguousCopies)
                {
                    if (!ambiguousSides.TryGetValue(copy, out var sides))
                    {
                        sides = new SortedSet<int>();
                        ambiguousSides[copy] = sides;
                    }

                    sides.Add(sideA);
                    sides.Add(sideB);
                    changed = true;
                }
            }
        }
        while (changed);

        var groups = ConnectedSets(links, ambiguousSides.Keys.ToHashSet())
            .Where(set => set.Count > 1)
            .ToList();
        return (groups, ambiguousSides);
    }

    private static List<(int SideA, int SideB)> Disagreements(List<int> set, IReadOnlyList<MediaFacts> copies, IdentitySettings settings)
    {
        var disagreements = new List<(int SideA, int SideB)>();
        foreach (var (i, a) in set.Index())
        {
            for (var j = i + 1; j < set.Count; j++)
            {
                var b = set[j];
                if (MediaIdentity.Disagree(copies[a], copies[b], settings))
                {
                    disagreements.Add((a, b));
                }
            }
        }

        return disagreements;
    }

    /// <summary>
    /// For each copy, the copies that satisfy the identity with it. Only copies sharing an
    /// identity key are compared: copies that satisfy the identity always share one.
    /// </summary>
    private static List<HashSet<int>> FindLinks(IReadOnlyList<MediaFacts> copies, IdentitySettings settings)
    {
        var buckets = new Dictionary<string, List<int>>();
        for (var i = 0; i < copies.Count; i++)
        {
            foreach (var key in MediaIdentity.GetKeys(copies[i], settings))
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
        foreach (var bucket in buckets.Values)
        {
            foreach (var (x, a) in bucket.Index())
            {
                for (var y = x + 1; y < bucket.Count; y++)
                {
                    var b = bucket[y];
                    if (!links[a].Contains(b)
                        && MediaIdentity.AreSame(copies[a], copies[b], settings))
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
        // Stryker disable once Initializer : links are symmetric, so any neighbour adds start back. A start with no neighbour
        // outside avoid gives an empty set instead of a singleton: a set of fewer than two copies has no disagreement and
        // is never a group, and the two-sided search never keeps a side in its intersection, as the other search avoids it.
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
