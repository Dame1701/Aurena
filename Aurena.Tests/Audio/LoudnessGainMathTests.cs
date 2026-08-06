// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Core.Configuration;
using Aurena.Core.Models;

namespace Aurena.Tests.Audio;

// The pure playback-gain maths: album-vs-track selection, enable, pre-amp, clip-prevention, fallback,
// and dB→linear conversion.
public sealed class LoudnessGainMathTests
{
    private static Loudness Sample(
        double trackGain, double albumGain, double trackPeak = 1.0, double albumPeak = 1.0)
        => new(trackGain, albumGain, trackPeak, albumPeak, IntegratedLufs: -18, ReferenceLufs: -18,
            LoudnessOrigin.DeepAnalysis);

    private static LoudnessSettings Settings(
        bool enabled = true,
        LoudnessGainMode mode = LoudnessGainMode.Auto,
        int preAmp = 0,
        bool preventClipping = false,
        int fallback = 0)
        => new()
        {
            Enabled = enabled,
            Mode = mode,
            PreAmpDb = preAmp,
            PreventClipping = preventClipping,
            FallbackGainDb = fallback
        };

    [Fact]
    public void Disabled_IsZeroGain_EvenWhenAnalysed()
    {
        Assert.Equal(0.0,
            LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(enabled: false), TrackPlayMode.Normal));
    }

    [Fact]
    public void Unanalysed_UsesFallbackGain()
    {
        Assert.Equal(4.0,
            LoudnessGainMath.ComputeGainDb(null, Settings(fallback: 4), TrackPlayMode.Normal));
    }

    [Fact]
    public void Auto_Normal_UsesAlbumGain()
    {
        Assert.Equal(-3.0,
            LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(), TrackPlayMode.Normal));
    }

    [Theory]
    [InlineData(TrackPlayMode.Shuffle)]
    [InlineData(TrackPlayMode.Repeat)]
    public void Auto_ShuffleOrRepeat_UsesTrackGain(TrackPlayMode mode)
    {
        Assert.Equal(-6.0, LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(), mode));
    }

    [Fact]
    public void ForcedTrackMode_UsesTrackGain_EvenInSequentialPlayback()
    {
        Assert.Equal(-6.0,
            LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(mode: LoudnessGainMode.Track), TrackPlayMode.Normal));
    }

    [Fact]
    public void ForcedAlbumMode_UsesAlbumGain_EvenInShuffle()
    {
        Assert.Equal(-3.0,
            LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(mode: LoudnessGainMode.Album), TrackPlayMode.Shuffle));
    }

    [Fact]
    public void PreAmp_IsAddedToTheGain()
    {
        Assert.Equal(-1.0,
            LoudnessGainMath.ComputeGainDb(Sample(-6, -3), Settings(preAmp: 2), TrackPlayMode.Normal));
    }

    [Fact]
    public void PreventClipping_CapsABoostToPeakHeadroom()
    {
        // A +6 dB track gain on a track that already peaks at 0 dBFS (peak 1.0) has zero headroom, so
        // clip-prevention caps the gain at 0 dB.
        var gain = LoudnessGainMath.ComputeGainDb(
            Sample(trackGain: 6, albumGain: 6, trackPeak: 1.0, albumPeak: 1.0),
            Settings(preventClipping: true), TrackPlayMode.Shuffle);
        Assert.Equal(0.0, gain, 6);
    }

    [Fact]
    public void PreventClipping_AllowsAttenuation_Untouched()
    {
        // Attenuation can never clip, so clip-prevention leaves a negative gain alone.
        var gain = LoudnessGainMath.ComputeGainDb(
            Sample(-6, -6, trackPeak: 1.0, albumPeak: 1.0),
            Settings(preventClipping: true), TrackPlayMode.Shuffle);
        Assert.Equal(-6.0, gain, 6);
    }

    [Fact]
    public void PreventClipping_AllowsHeadroomBoost_UpToTheCap()
    {
        // A track peaking at 0.5 (−6 dBFS) has 6 dB of headroom; a +3 dB boost fits and is untouched.
        var gain = LoudnessGainMath.ComputeGainDb(
            Sample(trackGain: 3, albumGain: 3, trackPeak: 0.5, albumPeak: 0.5),
            Settings(preventClipping: true), TrackPlayMode.Shuffle);
        Assert.Equal(3.0, gain, 6);
    }

    [Fact]
    public void ToLinear_ZeroDb_IsUnity()
    {
        Assert.Equal(1f, LoudnessGainMath.ToLinear(0.0), 5);
    }

    [Fact]
    public void ToLinear_PlusSixDb_DoublesAmplitude()
    {
        Assert.Equal(2f, LoudnessGainMath.ToLinear(20 * Math.Log10(2)), 4);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ToLinear_NonFinite_FallsBackToUnity(double gainDb)
    {
        Assert.Equal(1f, LoudnessGainMath.ToLinear(gainDb));
    }
}
