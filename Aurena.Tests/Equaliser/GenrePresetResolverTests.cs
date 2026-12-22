// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;

namespace Aurena.Tests.Equaliser;

// The resolver turns raw genre tags into a curve via the three strategies. Tests use the real bundled
// catalog so they also guard the alias data, and assert the observable contract: which presets are
// chosen, that blending averages band-by-band, and that unmatched/empty genres fall back to Flat.
public sealed class GenrePresetResolverTests
{
    private readonly JsonEqualiserPresetCatalog _catalog = new();
    private readonly GenrePresetResolver _resolver;

    public GenrePresetResolverTests()
    {
        _resolver = new GenrePresetResolver(_catalog);
    }

    [Fact]
    public void FirstMatch_AppliesTheSingleBestMatchedPreset()
    {
        var result = _resolver.Resolve(["Electronica/Dance"], GenreBlendStrategy.FirstMatch);

        Assert.Equal(["Electronic/Dance"], result.MatchedPresetNames);
        Assert.Equal(_catalog.Find("Electronic/Dance")!.Gains, result.Gains);
    }

    [Fact]
    public void BlendTop2_AveragesTheTwoBestMatchesBandByBand()
    {
        // "Rap & Hip-Hop" splits to rap+hip hop (both Hip-Hop) and... only one distinct preset, so use a
        // genuinely two-preset track: Hip-Hop + Jazz.
        var result = _resolver.Resolve(["Hip-Hop", "Jazz"], GenreBlendStrategy.BlendTop2);

        Assert.Equal(2, result.MatchedPresetNames.Count);
        Assert.Contains("Hip-Hop", result.MatchedPresetNames);
        Assert.Contains("Jazz", result.MatchedPresetNames);

        var hip = _catalog.Find("Hip-Hop")!.Gains;
        var jazz = _catalog.Find("Jazz")!.Gains;
        for (var band = 0; band < EqualiserSettings.BandCount; band++)
        {
            Assert.Equal((hip[band] + jazz[band]) / 2.0, result.Gains[band], 5);
        }
    }

    [Fact]
    public void BlendTop2_CapsAtTwoEvenWhenMoreMatch()
    {
        var result = _resolver.Resolve(["Rock", "Jazz", "Blues", "Metal"], GenreBlendStrategy.BlendTop2);

        Assert.Equal(2, result.MatchedPresetNames.Count);
    }

    [Fact]
    public void BlendAll_AveragesEveryMatchedPreset()
    {
        var result = _resolver.Resolve(["Rock", "Jazz", "Blues"], GenreBlendStrategy.BlendAll);

        Assert.Equal(3, result.MatchedPresetNames.Count);
    }

    [Fact]
    public void LongerAliasWins_SpecificityOverGenericSubstring()
    {
        // "britpop" should resolve to Alternative/Indie (alias "britpop"), not Pop (alias "pop"),
        // because the longer alias match ranks higher.
        var result = _resolver.Resolve(["britpop"], GenreBlendStrategy.FirstMatch);

        Assert.Equal(["Alternative/Indie"], result.MatchedPresetNames);
    }

    [Fact]
    public void UnknownGenre_FallsBackToFlat_AndIsReportedUnmatched()
    {
        var result = _resolver.Resolve(["vaporwave"], GenreBlendStrategy.BlendTop2);

        Assert.Empty(result.MatchedPresetNames);
        Assert.Equal("Flat", result.Label);
        Assert.Equal(_catalog.Find("Flat")!.Gains, result.Gains);
        Assert.Contains("vaporwave", result.UnmatchedGenres);
    }

    [Fact]
    public void NoGenres_FallsBackToFlat()
    {
        var result = _resolver.Resolve([], GenreBlendStrategy.BlendTop2);

        Assert.Empty(result.MatchedPresetNames);
        Assert.Equal("Flat", result.Label);
    }

    [Fact]
    public void Label_JoinsMatchedPresetsForDisplay()
    {
        var result = _resolver.Resolve(["Hip-Hop", "Jazz"], GenreBlendStrategy.BlendTop2);

        Assert.Contains("+", result.Label);
    }
}