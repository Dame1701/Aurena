// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;

namespace Aurena.Core.Equaliser;

public sealed class GenrePresetResolver(IEqualiserPresetCatalog catalog) : IGenrePresetResolver
{
    public EqualiserAutoResult Resolve(IEnumerable<string> rawGenres, GenreBlendStrategy strategy)
    {
        var tokens = GenreNormaliser.Normalise(rawGenres);

        var ranked = RankMatches(tokens);
        var unmatched = tokens.Where(t => !MatchesAnyPreset(t)).ToList();

        if (ranked.Count == 0)
        {
            return new EqualiserAutoResult(FlatGains(), [], unmatched);
        }

        var selected = Select(ranked, strategy);
        var gains = PresetGainBlender.Average(selected);

        return new EqualiserAutoResult(gains, selected.Select(p => p.Name).ToList(), unmatched);
    }

    // Presets whose aliases appear in any token, ordered best-match first. "Best" = the longest alias
    // matched (a proxy for specificity, so "britpop" prefers Alternative/Indie over a bare "pop" match),
    // tie-broken by catalog order.
    private List<EqualiserPreset> RankMatches(IReadOnlyList<string> tokens)
    {
        var scored = new List<(EqualiserPreset Preset, int Score, int Order)>();
        var order = 0;

        foreach (var preset in catalog.Presets)
        {
            var bestAliasLength = BestAliasLength(preset, tokens);
            if (bestAliasLength >= 0)
            {
                scored.Add((preset, bestAliasLength, order));
            }

            order++;
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Order)
            .Select(x => x.Preset)
            .ToList();
    }

    private static int BestAliasLength(EqualiserPreset preset, IReadOnlyList<string> tokens)
    {
        var best = -1;
        foreach (var alias in preset.GenreAliases)
        {
            foreach (var token in tokens)
            {
                if (token.Contains(alias, StringComparison.Ordinal) && alias.Length > best)
                {
                    best = alias.Length;
                }
            }
        }

        return best;
    }

    private bool MatchesAnyPreset(string token)
    {
        return catalog.Presets.Any(p => p.GenreAliases.Any(a => token.Contains(a, StringComparison.Ordinal)));
    }

    private static List<EqualiserPreset> Select(List<EqualiserPreset> ranked, GenreBlendStrategy strategy)
    {
        return strategy switch
        {
            GenreBlendStrategy.FirstMatch => ranked.Take(1).ToList(),
            GenreBlendStrategy.BlendTop2 => ranked.Take(2).ToList(),
            _ => ranked
        };
    }

    private double[] FlatGains()
    {
        var flat = catalog.Find("Flat");
        return flat is not null ? (double[])flat.Gains.Clone() : new double[EqualiserSettings.BandCount];
    }
}