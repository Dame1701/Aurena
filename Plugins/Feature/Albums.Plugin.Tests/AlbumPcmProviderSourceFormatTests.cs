// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;

namespace Albums.Plugin.Tests;

// The playing pipeline describes its own source. Nothing else opens the file: a second pipeline over a file
// this one already has open is what put three concurrent mp3 decode chains in the process at once, and the
// transport's readout was never worth that.
//
// Environment-gated like the other real-GStreamer tests: no usable runtime means skip rather than fail. On
// macOS a usable runtime means DYLD_FALLBACK_LIBRARY_PATH pointing at GStreamer's lib directory — without
// it this skips silently, exactly as it does on a box with no GStreamer at all.
public sealed class AlbumPcmProviderSourceFormatTests
{
    [Fact]
    public void A_playing_file_reports_its_own_format_from_the_pipeline_playing_it()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_source_{Guid.NewGuid():N}.wav");
        WavFixture.Write(path, duration: TimeSpan.FromMilliseconds(500));
        try
        {
            AudioSourceFormat? reported = null;
            using var provider = new AlbumPcmProvider(
                path, TimeSpan.FromMilliseconds(500), PcmFormat.StereoFloat(44100), sourceFormat: false,
                NullLogger.Instance);
            provider.SourceFormatResolved += format => reported = format;

            // Preroll is all this needs: the decoder has negotiated by the time playbin reaches PAUSED, so
            // no audio device has to be opened to learn what the file is.
            provider.Pause();
            WaitFor(() => reported?.Codec is { Length: > 0 }, TimeSpan.FromSeconds(5));

            // A 16-bit 44.1 kHz stereo PCM WAV, described as the file itself is — not as the bus carries it
            // (float, stereo, possibly resampled), which is all any later stage could still see.
            Assert.Equal("PCM", reported?.Codec);
            Assert.Equal(44100, reported?.SampleRate);
            Assert.Equal(16, reported?.BitDepth);
            Assert.Equal(2, reported?.ChannelCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // An AIFF holds raw PCM, so nothing decodes it and nothing posts an `audio-codec` tag — measured: where
    // wavparse posts "Uncompressed 16-bit PCM audio", aiffparse posts only `container-format`. Left at that
    // the strip showed an empty codec and, with no codec to recognise, no bit depth either — for the one new
    // format where the depth is the whole point of playing it.
    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    public void An_aiff_reports_pcm_and_its_own_width_though_no_codec_tag_is_posted(int bitsPerSample)
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_source_{Guid.NewGuid():N}.aiff");
        AiffFixture.Write(path, bitsPerSample: bitsPerSample, duration: TimeSpan.FromMilliseconds(500));
        try
        {
            AudioSourceFormat? reported = null;
            using var provider = new AlbumPcmProvider(
                path, TimeSpan.FromMilliseconds(500), PcmFormat.StereoFloat(44100), sourceFormat: false,
                NullLogger.Instance);
            provider.SourceFormatResolved += format => reported = format;

            provider.Pause();
            WaitFor(() => reported?.Codec is { Length: > 0 }, PrerollWatchdog.DefaultPatience);

            Assert.Equal("PCM", reported?.Codec);
            Assert.Equal(44100, reported?.SampleRate);
            Assert.Equal(bitsPerSample, reported?.BitDepth);
            Assert.Equal(2, reported?.ChannelCount);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // decodebin can lose a race against aiffparse, which pushes before decodebin has linked its pad, and the
    // pipeline then never prerolls. An AIFF plays through a chain linked before it starts, so with no watchdog to
    // restart it every attempt must still preroll on its own.
    [Fact]
    public void An_aiff_prerolls_every_time_with_no_watchdog_to_restart_it()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var path = Path.Combine(Path.GetTempPath(), $"aurena_source_{Guid.NewGuid():N}.aiff");
        AiffFixture.Write(path, bitsPerSample: 16, duration: TimeSpan.FromMilliseconds(200));
        var stalled = 0;
        try
        {
            // Act
            for (var attempt = 0; attempt < 60; attempt++)
            {
                AudioSourceFormat? reported = null;
                using var provider = new AlbumPcmProvider(
                    path, TimeSpan.FromMilliseconds(200), PcmFormat.StereoFloat(44100), sourceFormat: false,
                    NullLogger.Instance, Timeout.InfiniteTimeSpan);
                provider.SourceFormatResolved += format => reported = format;
                provider.Pause();
                if (!WaitFor(() => reported is not null, TimeSpan.FromSeconds(2)))
                {
                    stalled++;
                }
            }
        }
        finally
        {
            File.Delete(path);
        }

        // Assert
        Assert.Equal(0, stalled);
    }

    internal static bool WaitFor(Func<bool> condition, TimeSpan patience)
    {
        var deadline = DateTime.UtcNow + patience;
        while (DateTime.UtcNow < deadline && !condition())
        {
            Thread.Sleep(25);
        }

        return condition();
    }

    // Constructing the runtime is also what starts the shared GLib loop, without which no bus message —
    // the codec tag among them — is ever dispatched.
    internal static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("playbin", "probe") is not null
                   && ElementFactory.Make("identity", "probe-filter") is not null;
        }
        catch
        {
            return false;
        }
    }
}
