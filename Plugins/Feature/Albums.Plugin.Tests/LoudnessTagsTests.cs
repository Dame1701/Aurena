// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.MediaScan;

namespace Albums.Plugin.Tests;

// Step 4 of the loudness feature: the pure ReplayGain-tag → Loudness mapping (the free scan-time path).
public sealed class LoudnessTagsTests
{
    [Fact]
    public void FromReplayGain_maps_the_full_set_and_derives_the_integrated_loudness()
    {
        var loudness = LoudnessTags.FromReplayGain(
            trackGainDb: -6.5, trackPeak: 0.98, albumGainDb: -4.2, albumPeak: 1.01);

        Assert.NotNull(loudness);
        Assert.Equal(-6.5, loudness.TrackGainDb);
        Assert.Equal(-4.2, loudness.AlbumGainDb);
        Assert.Equal(0.98, loudness.TrackPeak);
        Assert.Equal(1.01, loudness.AlbumPeak);
        Assert.Equal(-18.0, loudness.ReferenceLufs);
        // Gain is target − measured, so measured = target − gain = −18 − (−6.5) = −11.5 LUFS.
        Assert.Equal(-11.5, loudness.IntegratedLufs, 3);
    }

    [Fact]
    public void FromReplayGain_with_no_gains_is_unanalysed()
    {
        Assert.Null(LoudnessTags.FromReplayGain(
            double.NaN, double.NaN, double.NaN, double.NaN));
    }

    [Fact]
    public void FromReplayGain_missing_album_gain_falls_back_to_the_track_figures()
    {
        var loudness = LoudnessTags.FromReplayGain(
            trackGainDb: -6.5, trackPeak: 0.98, albumGainDb: double.NaN, albumPeak: double.NaN);

        Assert.NotNull(loudness);
        Assert.Equal(-6.5, loudness.AlbumGainDb);
        Assert.Equal(0.98, loudness.AlbumPeak);
    }

    [Fact]
    public void FromReplayGain_missing_peak_defaults_to_full_scale()
    {
        var loudness = LoudnessTags.FromReplayGain(
            trackGainDb: -6.5, trackPeak: double.NaN, albumGainDb: -4.2, albumPeak: double.NaN);

        Assert.NotNull(loudness);
        Assert.Equal(1.0, loudness.TrackPeak);
        Assert.Equal(1.0, loudness.AlbumPeak);
    }
}
