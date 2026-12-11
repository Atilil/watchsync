using System;
using System.Collections.Generic;
using Jellyfin.Plugin.WatchSync.Utils;

namespace Jellyfin.Plugin.WatchSync.Services;

/// <summary>
/// Decides whether two copies are the same content, from their identity only
/// (never their file path).
/// </summary>
public static class MediaIdentity
{
    /// <summary>
    /// What the provider ids of two copies say about their identity.
    /// </summary>
    private enum IdComparison
    {
        /// <summary>At least one provider has the same id on both copies, and none has two different ids.</summary>
        Agree,

        /// <summary>A provider has two different ids: a disagreement.</summary>
        Disagree,

        /// <summary>No provider is present on both copies, so the ids cannot decide.</summary>
        Undecided,
    }

    /// <summary>
    /// Returns true when both copies are the same movie, or the same episode of the same series.
    /// </summary>
    /// <param name="a">First copy.</param>
    /// <param name="b">Second copy.</param>
    /// <param name="settings">Providers and title fallback; defaults to <see cref="IdentitySettings.Default"/>.</param>
    /// <returns>True if the two copies represent the same content.</returns>
    public static bool AreSame(MediaFacts a, MediaFacts b, IdentitySettings? settings = null)
    {
        settings ??= IdentitySettings.Default;

        if (a.Kind != b.Kind)
        {
            return false;
        }

        if (a.Kind == MediaKind.Episode)
        {
            if (a.Season is null || a.Episode is null || a.Season != b.Season || a.Episode != b.Episode)
            {
                return false;
            }

            return CompareIds(a.SeriesProviderIds, b.SeriesProviderIds, settings.SeriesProviders) == IdComparison.Agree;
        }

        return CompareIds(a.ProviderIds, b.ProviderIds, settings.MovieProviders) switch
        {
            IdComparison.Agree => true,
            IdComparison.Disagree => false,
            _ => settings.TitleFallback && TitleAndYearMatch(a, b),
        };
    }

    /// <summary>
    /// Returns true when the two copies explicitly contradict each other: different kinds, different
    /// episodes, or a provider with two different ids. Two copies that merely share nothing do not.
    /// </summary>
    /// <param name="a">First copy.</param>
    /// <param name="b">Second copy.</param>
    /// <param name="settings">Providers to compare, the title fallback being ignored; defaults to <see cref="IdentitySettings.Default"/>.</param>
    /// <returns>True if the two copies cannot be the same content.</returns>
    public static bool Disagree(MediaFacts a, MediaFacts b, IdentitySettings? settings = null)
    {
        settings ??= IdentitySettings.Default;

        if (a.Kind != b.Kind)
        {
            return true;
        }

        if (a.Kind == MediaKind.Episode)
        {
            return a.Season != b.Season
                || a.Episode != b.Episode
                || CompareIds(a.SeriesProviderIds, b.SeriesProviderIds, settings.SeriesProviders) == IdComparison.Disagree;
        }

        return CompareIds(a.ProviderIds, b.ProviderIds, settings.MovieProviders) == IdComparison.Disagree;
    }

    /// <summary>
    /// Identity keys of a copy, used to bucket candidate copies before confirming them with
    /// <see cref="AreSame"/>. Two copies of the same content share at least one key; sharing a key
    /// is not enough on its own (ids may conflict elsewhere).
    /// </summary>
    /// <param name="facts">The copy.</param>
    /// <param name="settings">Providers used, and whether to emit a title + year key for movies; defaults to <see cref="IdentitySettings.Default"/>.</param>
    /// <returns>Keys such as <c>movie:tmdb:438631</c> or <c>episode:tvdb:81189:s1e2</c>.</returns>
    public static IReadOnlyList<string> GetKeys(MediaFacts facts, IdentitySettings? settings = null)
    {
        settings ??= IdentitySettings.Default;

        var keys = new List<string>();

        if (facts.Kind == MediaKind.Episode)
        {
            if (facts.SeriesProviderIds is null || facts.Season is null || facts.Episode is null)
            {
                return keys;
            }

            foreach (var provider in settings.SeriesProviders)
            {
                if (facts.SeriesProviderIds.TryGetValue(provider, out var id) && !string.IsNullOrEmpty(id))
                {
                    keys.Add($"episode:{provider}:{id}:s{facts.Season}e{facts.Episode}".ToLowerInvariant());
                }
            }

            return keys;
        }

        foreach (var provider in settings.MovieProviders)
        {
            if (facts.ProviderIds.TryGetValue(provider, out var id) && !string.IsNullOrEmpty(id))
            {
                keys.Add($"movie:{provider}:{id}".ToLowerInvariant());
            }
        }

        if (settings.TitleFallback && facts.Year is not null)
        {
            var title = TitleUtils.NormalizeTitle(facts.Title);
            if (title.Length > 0)
            {
                keys.Add($"movie:title:{title}:{facts.Year}");
            }
        }

        return keys;
    }

    /// <summary>
    /// True when both copies have a production year, the same year, and the same normalized title.
    /// </summary>
    private static bool TitleAndYearMatch(MediaFacts a, MediaFacts b)
    {
        if (a.Year is null || a.Year != b.Year)
        {
            return false;
        }

        var titleA = TitleUtils.NormalizeTitle(a.Title);
        return titleA.Length > 0 && titleA == TitleUtils.NormalizeTitle(b.Title);
    }

    /// <summary>
    /// What the ids of the given providers say about two copies: see <see cref="IdComparison"/>.
    /// </summary>
    private static IdComparison CompareIds(
        IReadOnlyDictionary<string, string>? a,
        IReadOnlyDictionary<string, string>? b,
        IReadOnlyList<string> providers)
    {
        if (a is null || b is null)
        {
            return IdComparison.Undecided;
        }

        var anyMatch = false;
        foreach (var provider in providers)
        {
            // Two statements rather than one short-circuit condition: a mutated `||` would leave
            // idB unassigned, and Stryker then drops every mutant of this method as a compile error.
            var inA = a.TryGetValue(provider, out var idA);
            var inB = b.TryGetValue(provider, out var idB);
            if (!inA || !inB)
            {
                continue;
            }

            if (!string.Equals(idA, idB, StringComparison.OrdinalIgnoreCase))
            {
                return IdComparison.Disagree;
            }

            anyMatch = true;
        }

        return anyMatch ? IdComparison.Agree : IdComparison.Undecided;
    }
}
