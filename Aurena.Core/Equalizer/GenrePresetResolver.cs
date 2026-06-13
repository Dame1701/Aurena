// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;

namespace Aurena.Core.Equalizer;

public sealed class GenrePresetResolver(IEqualizerPresetCatalog catalog) : IGenrePresetResolver
{
    public EqualizerAutoResult Resolve(IEnumerable<string> rawGenres, GenreBlendStrategy strategy)
    {
        var tokens = GenreNormalizer.Normalize(rawGenres);

        var ranked = RankMatches(tokens);
        var unmatched = tokens.Where(t => !MatchesAnyPreset(t)).ToList();

        if (ranked.Count == 0)
        {
            return new EqualizerAutoResult(FlatGains(), [], unmatched);
        }

        var selected = Select(ranked, strategy);
        var gains = Blend(selected);

        return new EqualizerAutoResult(gains, selected.Select(p => p.Name).ToList(), unmatched);
    }

    // Presets whose aliases appear in any token, ordered best-match first. "Best" = the longest alias
    // matched (a proxy for specificity, so "britpop" prefers Alternative/Indie over a bare "pop" match),
    // tie-broken by catalog order.
    private List<EqualizerPreset> RankMatches(IReadOnlyList<string> tokens)
    {
        var scored = new List<(EqualizerPreset Preset, int Score, int Order)>();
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

    private static int BestAliasLength(EqualizerPreset preset, IReadOnlyList<string> tokens)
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

    private static List<EqualizerPreset> Select(List<EqualizerPreset> ranked, GenreBlendStrategy strategy)
    {
        return strategy switch
        {
            GenreBlendStrategy.FirstMatch => ranked.Take(1).ToList(),
            GenreBlendStrategy.BlendTop2 => ranked.Take(2).ToList(),
            _ => ranked
        };
    }

    private static double[] Blend(List<EqualizerPreset> presets)
    {
        var gains = new double[EqualizerSettings.BandCount];
        foreach (var preset in presets)
        {
            for (var band = 0; band < gains.Length && band < preset.Gains.Length; band++)
            {
                gains[band] += preset.Gains[band];
            }
        }

        for (var band = 0; band < gains.Length; band++)
        {
            gains[band] /= presets.Count;
        }

        return gains;
    }

    private double[] FlatGains()
    {
        var flat = catalog.Find("Flat");
        return flat is not null ? (double[])flat.Gains.Clone() : new double[EqualizerSettings.BandCount];
    }
}
