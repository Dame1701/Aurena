// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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
    [Fact]
    public void DescribeTooltip_for_an_unanalysed_track_says_so()
    {
        Assert.Equal("Gain: Not analysed", LoudnessBadge.DescribeTooltip(null));
    }

    [Fact]
    public void DescribeTooltip_leads_with_the_signed_track_gain_and_names_the_source()
    {
        var loudness = new Loudness(
            TrackGainDb: -6.5,
            AlbumGainDb: -4.2,
            TrackPeak: 0.98,
            AlbumPeak: 1.01,
            IntegratedLufs: -11.5,
            ReferenceLufs: -18.0,
            Origin: LoudnessOrigin.DeepAnalysis);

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
