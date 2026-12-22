// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// Environment-gated like the other real-GStreamer tests: no usable runtime means skip rather than fail. On
// macOS that means DYLD_FALLBACK_LIBRARY_PATH pointing at GStreamer's lib directory.
public sealed class AlbumPcmProviderSeekTests
{
    [Fact]
    public void Seeking_after_the_stream_has_ended_makes_the_provider_live_again()
    {
        // Arrange
        if (!AlbumPcmProviderSourceFormatTests.GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_seek_{Guid.NewGuid():N}.wav");
        WavFixture.Write(path, duration: TimeSpan.FromMilliseconds(300));
        try
        {
            using var provider = new AlbumPcmProvider(
                path, TimeSpan.FromMilliseconds(300), PcmFormat.StereoFloat(44100), sourceFormat: false,
                NullLogger.Instance);
            provider.Play();
            var ended = AlbumPcmProviderSourceFormatTests.WaitFor(
                () => provider.FillBuffer().HasEnded, TimeSpan.FromSeconds(10));
            Assert.True(ended);

            // Act
            provider.Seek(TimeSpan.Zero);
            var (_, hasEndedAfterSeek) = provider.FillBuffer();

            // Assert
            Assert.False(hasEndedAfterSeek);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
