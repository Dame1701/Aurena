// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Testing;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using Aurena.Audio.GStreamer.Native;
using Microsoft.Extensions.Logging.Abstractions;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// A pipeline that is not released keeps its bus — and the two file descriptors behind that bus — for the life
// of the process. Past FD_SETSIZE (1024) descriptors, GLib's select()-based g_poll on macOS faults and logs on
// every main-loop iteration, starving bus dispatch until the VU meter freezes, with nothing logged.
//
// This plugin builds pipelines of its own for encoding, waveform sampling, silence detection, extraction and
// disc preview — every one of them a per-operation pipeline, and every one leaked the same two descriptors.
// Driving the encoder end to end is the cheapest honest guard: it is a real pipeline through a real teardown.
//
// The count is the whole process's, so the test runs alone and reads it only once it has stopped moving.
// GStreamer runs a pipeline's streaming threads from a shared GLib thread pool, which keeps the last two alive
// for about half a second after the pipeline stops and then retires them. On windows-latest each pair holds
// five handles (three thread handles, two events), so a baseline read after they had retired and a final read
// straight after the last encode differed by exactly five, with nothing leaked. A leaked bus never closes, so
// waiting for the count to settle cannot hide one.
[Collection(nameof(GStreamerPipelineDescriptorLeakTests))]
public sealed class GStreamerPipelineDescriptorLeakTests : IDisposable
{
    // Enough cycles that a two-descriptor-per-pipeline leak clears the noise floor by a wide margin, while
    // keeping the encode work short.
    private const int Cycles = 12;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-fdleak-{Guid.NewGuid():N}");

    public GStreamerPipelineDescriptorLeakTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task Encoding_releases_the_descriptors_its_pipeline_opened()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime here — skip.
        }

        var source = Path.Combine(_root, "tone.wav");
        WriteShortSineWav(source);

        var descriptor = new FlacFormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };

        var run = 0;

        async Task EncodeOnce()
        {
            await encoder.EncodeAsync(
                source,
                Path.Combine(_root, $"out-{Interlocked.Increment(ref run)}.flac"),
                profile,
                new Progress<double>(_ => { }),
                CancellationToken.None);
        }

        // The first few encodes pull in plugin dylibs and the registry, which open descriptors that
        // legitimately stay open for the process. Let them settle before taking the baseline.
        for (var i = 0; i < 3; i++)
        {
            await EncodeOnce();
        }

        GioApplicationScan.WaitUntilDone();
        var before = SettledDescriptorCount();

        for (var i = 0; i < Cycles; i++)
        {
            await EncodeOnce();
        }

        var after = SettledDescriptorCount();
        var leaked = after - before;

        // Deliberately no forced collection: the production symptom is a process that never gets round to
        // reclaiming these, so the release has to be deterministic.
        Assert.True(
            leaked <= DescriptorLeakTolerance.For(Cycles),
            $"{Cycles} encodes leaked {leaked} file descriptors ({before} → {after}). Every pipeline and every "
            + "bus reference must be released — a leak here walks descriptor numbers past "
            + "FD_SETSIZE and starves the GLib main loop, which silently kills bus dispatch.");
    }

    // The count once it has held still for a second, comfortably past the half second the pool's idle threads
    // linger. A count that never settles is read as it stands at the deadline and judged as it is.
    private static int SettledDescriptorCount()
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var count = CountOpenDescriptors();
        var steadySince = DateTime.UtcNow;
        while (DateTime.UtcNow - steadySince < TimeSpan.FromSeconds(1) && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(100);
            var next = CountOpenDescriptors();
            if (next != count)
            {
                count = next;
                steadySince = DateTime.UtcNow;
            }
        }

        return count;
    }

    // The process's own open descriptors. Both platforms expose them as a directory listing; the enumeration
    // opens one descriptor of its own, but identically for both readings, so it cancels out.
    private static int CountOpenDescriptors()
    {
        // Windows has no descriptor table to list. A bus's GstPoll holds a kernel event there, so a leaked
        // pipeline shows up in the process's handle count instead.
        if (OperatingSystem.IsWindows())
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return process.HandleCount;
        }

        var path = OperatingSystem.IsMacOS() ? "/dev/fd" : "/proc/self/fd";
        return Directory.EnumerateFileSystemEntries(path).Count();
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            return GstElement.IsAvailable("flacenc");
        }
        catch
        {
            return false;
        }
    }

    // A fifth of a second of 440 Hz stereo — enough to drive a real encode, short enough to run Cycles times.
    private static void WriteShortSineWav(string path)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        const double seconds = 0.2;

        var frames = (int)(sampleRate * seconds);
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
        w.Write(sampleRate * channels * bitsPerSample / 8);
        w.Write(blockAlign);
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(dataSize);

        for (var i = 0; i < frames; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440.0 * i / sampleRate) * 0.5 * short.MaxValue);
            w.Write(sample);
            w.Write(sample);
        }
    }
}

[CollectionDefinition(nameof(GStreamerPipelineDescriptorLeakTests), DisableParallelization = true)]
public sealed class GStreamerPipelineDescriptorLeakCollection;
