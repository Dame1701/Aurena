// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// Step 3 of the loudness feature: the read-only badge summarises a measurement in its tooltip (the glyph
// itself only shows lit/dim). Guards the number formatting — the drawing is left untested, like
// StarRatingControl.
public sealed class LoudnessBadgeTests
{
    private static readonly Loudness Sample = new(-6.5, -4.2, 0.98, 1.01, -11.5, -18.0, LoudnessOrigin.DeepAnalysis);

    [Fact]
    public void DescribeTooltip_for_an_unanalysed_track_says_so()
    {
        Assert.Equal("Gain: Not analysed", LoudnessBadge.DescribeTooltip(null));
    }

    [Fact]
    public void StateOf_walks_a_row_through_the_run_dim_then_half_then_full()
    {
        // The three things the glyph says, in the order a running analysis produces them: nothing yet, this
        // track measured (half strength, because its album's figures are still being combined), then the
        // committed measurement at full strength.
        Assert.Equal(LoudnessBadge.GlyphState.Unanalysed, LoudnessBadge.StateOf(null, false));
        Assert.Equal(LoudnessBadge.GlyphState.Measured, LoudnessBadge.StateOf(null, true));
        Assert.Equal(LoudnessBadge.GlyphState.Analysed, LoudnessBadge.StateOf(Sample, false));
    }

    [Fact]
    public void StateOf_prefers_a_stored_measurement_over_the_transient_flag()
    {
        // The group committed while the row still carries the flag from its own measurement — it is analysed
        // outright now, so it must not stay at half strength.
        Assert.Equal(LoudnessBadge.GlyphState.Analysed, LoudnessBadge.StateOf(Sample, true));
    }

    [Fact]
    public void DescribeTooltip_for_a_track_just_measured_does_not_claim_it_is_unanalysed()
    {
        // The glyph is lit for a track the running analysis has measured but whose group has not committed
        // yet, so the tooltip must not contradict it with "Not analysed" — the figures are simply still
        // coming.
        Assert.Equal("Gain: Just measured…", LoudnessBadge.DescribeTooltip(null, true));
    }

    [Fact]
    public void DescribeTooltip_prefers_the_stored_value_once_it_arrives()
    {
        // The committed value supersedes the transient lit state — the badge shows real figures, not the
        // placeholder, even while the row still carries the measured flag.
        var loudness = new Loudness(-6.5, -4.2, 0.98, 1.01, -11.5, -18.0, LoudnessOrigin.DeepAnalysis);

        Assert.Equal(
            LoudnessBadge.DescribeTooltip(loudness),
            LoudnessBadge.DescribeTooltip(loudness, true));
    }

    [Fact]
    public void DescribeTooltip_leads_with_the_signed_track_gain_and_names_the_source()
    {
        var loudness = new Loudness(
            -6.5,
            -4.2,
            0.98,
            1.01,
            -11.5,
            -18.0,
            LoudnessOrigin.DeepAnalysis);

        Assert.Equal("Gain: -6.5 dB (Deep)", LoudnessBadge.DescribeTooltip(loudness));
    }

    [Fact]
    public void DescribeTooltip_shows_a_zero_gain_with_a_sign_free_zero()
    {
        var loudness = new Loudness(0, 0, 1.0, 1.0, -18.0, -18.0, LoudnessOrigin.DeepAnalysis);

        Assert.Equal("Gain: 0.0 dB (Deep)", LoudnessBadge.DescribeTooltip(loudness));
    }

    [Theory]
    [InlineData(LoudnessOrigin.DeepAnalysis, "Gain: -6.5 dB (Deep)")]
    [InlineData(LoudnessOrigin.ReplayGainTag, "Gain: -6.5 dB (ReplayGain)")]
    [InlineData(LoudnessOrigin.AppleSoundCheck, "Gain: -6.5 dB (Sound Check)")]
    // A value migrated from before origin tracking (None) has no meaningful source to name.
    [InlineData(LoudnessOrigin.None, "Gain: -6.5 dB")]
    public void DescribeTooltip_labels_each_source(LoudnessOrigin origin, string expected)
    {
        var loudness = new Loudness(-6.5, -4.2, 0.98, 1.01, -11.5, -18.0, origin);

        Assert.Equal(expected, LoudnessBadge.DescribeTooltip(loudness));
    }
}