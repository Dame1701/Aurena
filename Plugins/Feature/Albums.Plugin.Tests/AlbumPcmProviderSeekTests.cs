// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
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
        var startedAt = DateTime.UtcNow;
        var phases = Stopwatch.StartNew();
        if (!AlbumPcmProviderSourceFormatTests.GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var runtimeTime = phases.Elapsed;
        var path = Path.Combine(Path.GetTempPath(), $"aurena_seek_{Guid.NewGuid():N}.wav");
        WavFixture.Write(path, duration: TimeSpan.FromMilliseconds(300));
        try
        {
            phases.Restart();
            using var provider = new AlbumPcmProvider(
                path, TimeSpan.FromMilliseconds(300), PcmFormat.StereoFloat(44100), sourceFormat: false,
                NullLogger.Instance);
            var constructTime = phases.Elapsed;
            phases.Restart();
            provider.Play();
            var playTime = phases.Elapsed;
            phases.Restart();
            var ended = AlbumPcmProviderSourceFormatTests.WaitFor(
                () => provider.FillBuffer().HasEnded, TimeSpan.FromSeconds(10));
            var waitTime = phases.Elapsed;

            // On windows-latest this has failed with the test thread blocked for 20-60 s outside its 10 s wait.
            // The timings say which call it was blocked in; CI uploads a GStreamer log of the same run to match
            // them against.
            Assert.True(ended,
                $"Not ended. Started {startedAt:HH:mm:ss.fff} UTC; runtime {runtimeTime.TotalMilliseconds:0} ms, "
                + $"construct {constructTime.TotalMilliseconds:0} ms, Play {playTime.TotalMilliseconds:0} ms, "
                + $"wait {waitTime.TotalMilliseconds:0} ms, pid {Environment.ProcessId}");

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
