// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// What the probe reads from real files, and its bitrate fallback for streams that report none. A podcast
// enclosure is an http(s) URL, which the probe's discoverer reads happily but which has no file length on disk
// to average over. The real-file tests return early (green) where GStreamer is not installed.
public sealed class AudioFileProbeTests : IDisposable
{
    private const ulong TwoSeconds = 2_000_000_000;

    private readonly AudioFileProbe _probe = new(NullLogger<AudioFileProbe>.Instance);
    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");
    private string? _rendered;

    public void Dispose()
    {
        File.Delete(_tempFile);
        if (_rendered is not null)
        {
            File.Delete(_rendered);
        }
    }

    [Fact]
    public void A_flac_file_reports_its_codec_rate_channels_and_depth()
    {
        if (!NativeMedia.Available)
        {
            return;
        }

        // Arrange
        _rendered = NativeMedia.Render("flacenc", "flac");

        // Act
        var info = _probe.Probe(_rendered);

        // Assert
        Assert.NotNull(info);
        Assert.Equal("FLAC", info.Codec);
        Assert.Equal(44100, info.SampleRateHz);
        Assert.Equal(2, info.Channels);
        Assert.Equal(16, info.BitDepth);
    }

    [Fact]
    public void A_wav_file_reports_its_exact_pcm_bitrate()
    {
        if (!NativeMedia.Available)
        {
            return;
        }

        // Arrange
        _rendered = NativeMedia.Render("wavenc", "wav");

        // Act
        var info = _probe.Probe(_rendered);

        // Assert
        Assert.NotNull(info);
        Assert.Equal("PCM", info.Codec);
        Assert.Equal(1411, info.BitrateKbps);
        Assert.False(info.BitrateIsApproximate);
    }

    [Fact]
    public void A_missing_file_reports_nothing()
    {
        if (!NativeMedia.Available)
        {
            return;
        }

        // Act
        var info = _probe.Probe(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.flac"));

        // Assert
        Assert.Null(info);
    }

    [Fact]
    public void A_local_file_averages_its_size_over_its_duration()
    {
        // Arrange
        File.WriteAllBytes(_tempFile, new byte[16_000]);

        // Act
        var kbps = AudioFileProbe.FileAverageBitrateKbps(_tempFile, TwoSeconds);

        // Assert
        Assert.Equal(64, kbps);
    }

    [Theory]
    [InlineData("https://example.com/episode.mp3")]
    [InlineData("http://example.com/episode.mp3")]
    public void A_remote_enclosure_has_no_file_to_average_so_reports_no_bitrate(string url)
    {
        // Arrange & Act
        var kbps = AudioFileProbe.FileAverageBitrateKbps(url, TwoSeconds);

        // Assert
        Assert.Equal(0, kbps);
    }
}
