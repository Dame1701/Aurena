// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text;
using Aurena.Audio.GStreamer;
using Aurena.Core.Streaming;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Aurena.Audio.GStreamer.Native;
using Task = System.Threading.Tasks.Task;

namespace Aurena.Tests.Services;

// Step 5b: smoke tests for the real GStreamer rganalysis pipeline. Environment-gated — if GStreamer or the
// rganalysis element isn't available (e.g. a headless CI without gst-plugins-good), the tests return early
// rather than fail, exactly like the deep analyser degrades when no audio backend is present. The precise
// numbers rganalysis produces are version-dependent, so these assert shape (a finite gain, a sane peak,
// consistent LUFS) rather than exact dB — the album-gain maths is pinned separately in AlbumLoudnessTests.
public sealed class GStreamerLoudnessAnalyserTests
{
    [Fact]
    public async Task AnalyseFileAsync_measures_a_real_tone()
    {
        if (!TryCreateAnalyser(out var analyser))
        {
            return; // GStreamer / rganalysis unavailable — skip.
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_rg_{Guid.NewGuid():N}.wav");
        WriteSineWav(path, 0.5);
        try
        {
            var measurement = await analyser.AnalyseFileAsync(path, CancellationToken.None);

            Assert.NotNull(measurement);
            Assert.True(double.IsFinite(measurement.TrackGainDb), "track gain should be finite");
            // A 0.5-amplitude sine peaks at ~0.5 full-scale.
            Assert.InRange(measurement.TrackPeak, 0.3, 0.7);
            Assert.Equal(-18.0, measurement.ReferenceLufs);
            Assert.Equal(-18.0 - measurement.TrackGainDb, measurement.IntegratedLufs, 6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AnalyseFileAsync_returns_null_for_an_undecodable_file()
    {
        if (!TryCreateAnalyser(out var analyser))
        {
            return;
        }

        var path = Path.Combine(Path.GetTempPath(), $"aurena_rg_{Guid.NewGuid():N}.wav");
        File.WriteAllText(path, "this is not audio");
        try
        {
            // A file GStreamer can't decode is an un-analysable file, not a crash: null → caller marks Failed.
            Assert.Null(await analyser.AnalyseFileAsync(path, CancellationToken.None));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AnalysePcmAsync_measures_a_real_tone_from_synthesised_pcm()
    {
        if (!TryCreateAnalyser(out var analyser))
        {
            return; // GStreamer / rganalysis unavailable — skip.
        }

        // The retro path: raw interleaved S16LE PCM pushed straight into rganalysis, no file to decode.
        await using var stream = new PcmStream(44100, 2, SinePcm(amplitude: 0.5));
        var measurement = await analyser.AnalysePcmAsync(stream, CancellationToken.None);

        Assert.NotNull(measurement);
        Assert.True(double.IsFinite(measurement.TrackGainDb), "track gain should be finite");
        Assert.InRange(measurement.TrackPeak, 0.3, 0.7);
        Assert.Equal(-18.0, measurement.ReferenceLufs);
        Assert.Equal(-18.0 - measurement.TrackGainDb, measurement.IntegratedLufs, 6);
    }

    // Zero channels cannot be negotiated, so the pipeline errors while the pump is still pushing an endless
    // stream. The pump then blocks on the full appsrc queue, and the analysis must still finish.
    [Fact]
    public async Task AnalysePcmAsync_finishes_when_the_pipeline_fails_while_the_pump_is_blocked()
    {
        if (!TryCreateAnalyser(out var analyser))
        {
            return; // GStreamer / rganalysis unavailable — skip.
        }

        // Arrange
        await using var stream = new PcmStream(44100, 0, new EndlessSilenceStream());

        // Act
        var analysis = analyser.AnalysePcmAsync(stream, CancellationToken.None);
        var finished = await Task.WhenAny(analysis, Task.Delay(TimeSpan.FromSeconds(15))) == analysis;

        // Assert
        Assert.True(finished, "the analysis hung waiting for a pump blocked on a full appsrc queue");
        Assert.Null(await analysis);
    }

    private static bool TryCreateAnalyser(out GStreamerLoudnessAnalyser analyser)
    {
        analyser = null!;
        try
        {
            var runtime = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            if (!GstElement.IsAvailable("rganalysis"))
            {
                return false;
            }

            analyser = new GStreamerLoudnessAnalyser(runtime, NullLogger<GStreamerLoudnessAnalyser>.Instance);
            return true;
        }
        catch
        {
            // No usable GStreamer runtime in this environment.
            return false;
        }
    }

    // One second of a 440 Hz stereo sine as raw interleaved little-endian 16-bit PCM — what an
    // IDecodableSourceProvider hands the analyser, minus any container.
    private static MemoryStream SinePcm(double amplitude)
    {
        const int sampleRate = 44100;
        const double seconds = 1.0;
        const double frequency = 440.0;
        var frames = (int)(sampleRate * seconds);

        var ms = new MemoryStream(frames * 4);
        using (var w = new BinaryWriter(ms, Encoding.Default, true))
        {
            for (var i = 0; i < frames; i++)
            {
                var sample = (short)(Math.Sin(2 * Math.PI * frequency * i / sampleRate) * amplitude * short.MaxValue);
                w.Write(sample);
                w.Write(sample);
            }
        }

        ms.Position = 0;
        return ms;
    }

    private static void WriteSineWav(string path, double amplitude)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        const double seconds = 1.0;
        const double frequency = 440.0;

        var frames = (int)(sampleRate * seconds);
        var byteRate = sampleRate * channels * bitsPerSample / 8;
        var blockAlign = (short)(channels * bitsPerSample / 8);
        var dataSize = frames * blockAlign;

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataSize);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write(channels);
        w.Write(sampleRate);
        w.Write(byteRate);
        w.Write(blockAlign);
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(dataSize);

        for (var i = 0; i < frames; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * frequency * i / sampleRate) * amplitude * short.MaxValue);
            w.Write(sample);
            w.Write(sample);
        }
    }
}