// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;

namespace AudioTransformation.Plugin.Tests;

// IEncodingFormatDescriptor.ClampStreamingBitrate honours a Subsonic client's maxBitRate by reducing the
// target bitrate before the streaming encoder is built. It's a pure settings transform (no GStreamer), so
// these pin the semantics directly: bitrate-oriented modes are capped to the ceiling, quality/VBR modes and
// lossless FLAC are left untouched (their real rate is content-dependent and maxBitRate is advisory), and a
// cap of 0 is always a no-op. A cap above the configured rate must never raise it.
public sealed class StreamingBitrateClampTests
{
    // ── MP3 ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Mp3_Cbr_ClampsDownToCap_ButNeverUp()
    {
        var clamped = ClampMp3(new Mp3ProfileSettings
        {
            Mode = Mp3Mode.CBR,
            CbrBitrate = 320
        }, 128);
        Assert.Equal(128, clamped.CbrBitrate);

        var underCap = ClampMp3(new Mp3ProfileSettings
        {
            Mode = Mp3Mode.CBR,
            CbrBitrate = 96
        }, 128);
        Assert.Equal(96, underCap.CbrBitrate);
    }

    [Fact]
    public void Mp3_Abr_ClampsTheMeanBitrate()
        => Assert.Equal(
            128, ClampMp3(new Mp3ProfileSettings
            {
                Mode = Mp3Mode.ABR,
                AbrMeanBitrate = 256
            }, 128).AbrMeanBitrate);

    [Fact]
    public void Mp3_Vbr_IsLeftUntouched()
    {
        var clamped = ClampMp3(new Mp3ProfileSettings
        {
            Mode = Mp3Mode.VBR,
            VbrQuality = 2
        }, 64);
        Assert.Equal(Mp3Mode.VBR, clamped.Mode);
        Assert.Equal(2, clamped.VbrQuality);
    }

    [Fact]
    public void Mp3_NoCap_IsANoOp()
        => Assert.Equal(320, ClampMp3(new Mp3ProfileSettings
        {
            Mode = Mp3Mode.CBR,
            CbrBitrate = 320
        }, 0).CbrBitrate);

    // ── Ogg ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Ogg_BitrateMode_ClampsTargetAndKeepsAFloorBelowTheCeiling()
    {
        var clamped = ClampOgg(
            new OggProfileSettings
            {
                Mode = OggMode.Bitrate,
                TargetBitrate = 256,
                MinBitrate = 192,
                MaxBitrate = 320
            },
            128);
        Assert.Equal(128, clamped.TargetBitrate);
        Assert.Equal(128, clamped.MaxBitrate);
        Assert.Equal(128, clamped.MinBitrate); // floor dropped so it isn't left above the ceiling
    }

    [Fact]
    public void Ogg_QualityMode_IsLeftUntouched()
    {
        var clamped = ClampOgg(new OggProfileSettings
        {
            Mode = OggMode.Quality,
            Quality = 6
        }, 64);
        Assert.Equal(OggMode.Quality, clamped.Mode);
        Assert.Equal(6, clamped.Quality);
    }

    // ── AAC ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void Aac_Cbr_ClampsTheTargetBitrate()
        => Assert.Equal(
            96, ClampAac(new AacProfileSettings
            {
                RateControl = AacRateControl.CBR,
                Bitrate = 256
            }, 96).Bitrate);

    [Fact]
    public void Aac_Vbr_ClampsThePeakCeilingWhenOneIsSet_ElseLeavesItAlone()
    {
        var withPeak = ClampAac(
            new AacProfileSettings
            {
                RateControl = AacRateControl.VBR,
                VbrPreset = 4,
                PeakBitrate = 320
            }, 128);
        Assert.Equal(128, withPeak.PeakBitrate);
        Assert.Equal(4, withPeak.VbrPreset);

        var noPeak = ClampAac(
            new AacProfileSettings
            {
                RateControl = AacRateControl.VBR,
                VbrPreset = 4,
                PeakBitrate = 0
            }, 128);
        Assert.Equal(0, noPeak.PeakBitrate);
    }

    // ── FLAC ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void Flac_IsLossless_SoTheCapIsANoOp()
    {
        // FLAC keeps the interface's default no-op, reachable only through the interface.
        IEncodingFormatDescriptor descriptor = new FlacFormatDescriptor();
        var data = descriptor.CreateDefaultData();
        Assert.Equal(data, descriptor.ClampStreamingBitrate(data, 128));
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────

    private static Mp3ProfileSettings ClampMp3(Mp3ProfileSettings settings, int cap)
        => JsonSerializer.Deserialize(
            new Mp3FormatDescriptor().ClampStreamingBitrate(
                JsonSerializer.Serialize(settings, EncodingJsonContext.Default.Mp3ProfileSettings), cap),
            EncodingJsonContext.Default.Mp3ProfileSettings)!;

    private static OggProfileSettings ClampOgg(OggProfileSettings settings, int cap)
        => JsonSerializer.Deserialize(
            new OggFormatDescriptor().ClampStreamingBitrate(
                JsonSerializer.Serialize(settings, EncodingJsonContext.Default.OggProfileSettings), cap),
            EncodingJsonContext.Default.OggProfileSettings)!;

    private static AacProfileSettings ClampAac(AacProfileSettings settings, int cap)
        => JsonSerializer.Deserialize(
            new AacFormatDescriptor().ClampStreamingBitrate(
                JsonSerializer.Serialize(settings, EncodingJsonContext.Default.AacProfileSettings), cap),
            EncodingJsonContext.Default.AacProfileSettings)!;
}