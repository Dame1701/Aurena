// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Tests.Core;

// The scanning precedence rules: a lower-authority source never overwrites a higher one, and a deep sweep
// resumes by skipping tracks already deep-analysed or terminally failed.
public sealed class LoudnessOriginRulesTests
{
    [Theory]
    // A deep analysis supersedes anything (including a refresh of itself).
    [InlineData(LoudnessOrigin.DeepAnalysis, LoudnessOrigin.DeepAnalysis, true)]
    [InlineData(LoudnessOrigin.DeepAnalysis, LoudnessOrigin.ReplayGainTag, true)]
    [InlineData(LoudnessOrigin.DeepAnalysis, LoudnessOrigin.None, true)]
    // A tag read never clobbers a deep analysis — the rule the user cares about.
    [InlineData(LoudnessOrigin.ReplayGainTag, LoudnessOrigin.DeepAnalysis, false)]
    [InlineData(LoudnessOrigin.AppleSoundCheck, LoudnessOrigin.DeepAnalysis, false)]
    // ReplayGain outranks Sound Check (the open standard is the more precise measurement).
    [InlineData(LoudnessOrigin.ReplayGainTag, LoudnessOrigin.AppleSoundCheck, true)]
    [InlineData(LoudnessOrigin.AppleSoundCheck, LoudnessOrigin.ReplayGainTag, false)]
    // Any real source upgrades an unknown (migrated) origin.
    [InlineData(LoudnessOrigin.AppleSoundCheck, LoudnessOrigin.None, true)]
    public void Supersedes_follows_the_authority_ladder(
        LoudnessOrigin incoming, LoudnessOrigin existing, bool expected)
    {
        Assert.Equal(expected, LoudnessOriginRules.Supersedes(incoming, existing));
    }

    [Theory]
    // Already deep-analysed → nothing better to produce, skip.
    [InlineData(LoudnessOrigin.DeepAnalysis, LoudnessState.Analysed, false)]
    // Tag-derived or unknown values are still worth a real measurement.
    [InlineData(LoudnessOrigin.ReplayGainTag, LoudnessState.Analysed, true)]
    [InlineData(LoudnessOrigin.AppleSoundCheck, LoudnessState.Analysed, true)]
    [InlineData(LoudnessOrigin.None, LoudnessState.Unanalysed, true)]
    // A failed file is terminal — a resume must not re-hammer it.
    [InlineData(LoudnessOrigin.None, LoudnessState.Failed, false)]
    public void NeedsDeepAnalysis_skips_deep_and_failed_only(
        LoudnessOrigin origin, LoudnessState state, bool expected)
    {
        Assert.Equal(expected, LoudnessOriginRules.NeedsDeepAnalysis(origin, state));
    }
}