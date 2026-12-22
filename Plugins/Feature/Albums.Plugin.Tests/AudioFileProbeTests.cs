// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;

namespace Albums.Plugin.Tests;

// The probe's bitrate fallback for streams that report none. A podcast enclosure is an http(s) URL, which
// the probe's discoverer reads happily but which has no file length on disk to average over.
public sealed class AudioFileProbeTests : IDisposable
{
    private const ulong TwoSeconds = 2_000_000_000;

    private readonly string _tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.bin");

    public void Dispose()
    {
        File.Delete(_tempFile);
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
