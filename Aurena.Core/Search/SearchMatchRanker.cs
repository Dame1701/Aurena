// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Search;

// The single, shared relevance ranker for global search. Providers do the matching through their own fast
// index and hand back candidates; the host classifies each candidate's visible text against the query here
// and orders the merged set. One ranking implementation → results from different plugins are comparable by
// construction, with no per-plugin index score leaking into the merge. Pure and dependency-free so it lives
// in Core (mechanism, not policy) and is unit-tested in isolation.
public static class SearchMatchRanker
{
    // Classifies how well a single candidate string matches the query. Case-insensitive; the query is
    // trimmed; an empty or whitespace query matches nothing.
    public static MatchTier Classify(string query, string candidate)
    {
        query = query.Trim();
        if (query.Length == 0)
        {
            return MatchTier.None;
        }

        if (candidate.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return MatchTier.ExactTitle;
        }

        if (candidate.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return MatchTier.TitlePrefix;
        }

        // TitlePrefix already covers the first word, so this only ever fires for a later word.
        foreach (var word in candidate.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                return MatchTier.WordPrefix;
            }
        }

        return candidate.Contains(query, StringComparison.OrdinalIgnoreCase)
            ? MatchTier.Substring
            : MatchTier.None;
    }

    // Classifies an item by its strongest match across several fields — a hit in any field counts, so a
    // result that matches on its subtitle (artist / album / collection), not its title, still ranks. Null
    // fields are skipped; the best (lowest-ordinal) tier wins.
    public static MatchTier ClassifyBest(string query, params string?[] candidates)
    {
        var best = MatchTier.None;
        foreach (var candidate in candidates)
        {
            if (candidate is null)
            {
                continue;
            }

            var tier = Classify(query, candidate);
            if (tier < best)
            {
                best = tier;
            }
        }

        return best;
    }

    // Ranks items by match quality against the query: classifies each item by the strongest tier across its
    // rank fields, drops non-matches, and orders by (tier, then the tie-break key) for a stable, deterministic
    // result. The tie-break is a single designated key (the primary title) so equal-tier rows read predictably.
    public static IReadOnlyList<T> Order<T>(
        IEnumerable<T> items, string query, Func<T, string?[]> rankFields, Func<T, string> tieBreak)
        => items
            .Select(item => (item, tier: ClassifyBest(query, rankFields(item))))
            .Where(x => x.tier != MatchTier.None)
            .OrderBy(x => x.tier)
            .ThenBy(x => tieBreak(x.item), StringComparer.OrdinalIgnoreCase)
            .Select(x => x.item)
            .ToList();
}