// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Tests.Services;

// Step 5b: the pure album-gain combination — the one bit of loudness DSP that isn't GStreamer's.
public sealed class AlbumLoudnessTests
{
    private static (double, TimeSpan) Track(double gainDb, double seconds)
        => (gainDb, TimeSpan.FromSeconds(seconds));

    [Fact]
    public void CombineGainDb_of_no_tracks_is_zero()
    {
        Assert.Equal(0.0, AlbumLoudness.CombineGainDb([]));
    }

    [Fact]
    public void CombineGainDb_of_a_single_track_is_its_own_gain()
    {
        Assert.Equal(-6.0, AlbumLoudness.CombineGainDb([Track(-6.0, 180)]), 6);
    }

    [Fact]
    public void CombineGainDb_of_equal_tracks_is_that_gain()
    {
        Assert.Equal(-6.0, AlbumLoudness.CombineGainDb([Track(-6.0, 200), Track(-6.0, 200)]), 6);
    }

    [Fact]
    public void CombineGainDb_is_the_energy_mean_not_the_arithmetic_mean()
    {
        // -6 and +6 average to 0 arithmetically, but the louder track dominates the album's energy, so the
        // album needs ~-3.25 dB of attenuation, not 0.
        var albumGain = AlbumLoudness.CombineGainDb([Track(-6.0, 200), Track(6.0, 200)]);

        Assert.Equal(-3.2546, albumGain, 3);
    }

    [Fact]
    public void CombineGainDb_weights_by_duration()
    {
        // A long loud track (-6, 300s) and a short quiet one (+6, 60s): the album gain sits close to the
        // long track that dominates the running time.
        var albumGain = AlbumLoudness.CombineGainDb([Track(-6.0, 300), Track(6.0, 60)]);

        Assert.Equal(-5.263, albumGain, 3);
    }

    [Fact]
    public void CombineGainDb_falls_back_to_equal_weights_when_durations_are_zero()
    {
        // Same two gains, no durations → equal weighting, so it matches the equal-duration energy mean.
        var albumGain = AlbumLoudness.CombineGainDb([Track(-6.0, 0), Track(6.0, 0)]);

        Assert.Equal(-3.2546, albumGain, 3);
    }

    [Fact]
    public void CombinePeak_is_the_maximum_track_peak()
    {
        Assert.Equal(1.01, AlbumLoudness.CombinePeak([0.8, 1.01, 0.95]));
        Assert.Equal(0.0, AlbumLoudness.CombinePeak([]));
    }
}