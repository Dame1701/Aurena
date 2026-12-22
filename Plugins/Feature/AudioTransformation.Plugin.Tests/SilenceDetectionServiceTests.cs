// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.TrackSplitter;
using Microsoft.Extensions.Logging.Abstractions;

namespace AudioTransformation.Plugin.Tests;

// The silence pass runs a real pipeline: decode, resample to mono float, pull blocks from an appsink and
// analyse them. A track-silence-track file shows it end to end, with and without the WAV pre-conversion.
public sealed class SilenceDetectionServiceTests : IDisposable
{
    private const int SampleRate = 44100;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-silence-{Guid.NewGuid():N}");

    public SilenceDetectionServiceTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, true);

    [GStreamerTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_gap_between_two_tones_is_found_as_one_split_point(bool preConvertToWav)
    {
        // Arrange: one second of tone, one of silence, one of tone.
        var path = Path.Combine(_root, "gap.wav");
        WriteToneSilenceTone(path);
        var service = new SilenceDetectionService(TestGStreamer.Runtime, NullLogger<SilenceDetectionService>.Instance);

        // Act
        var result = await service.DetectSplitPointsAsync(
            path, -40, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(500), preConvertToWav,
            null, CancellationToken.None);

        // Assert
        Assert.InRange(result.ActualDuration.TotalSeconds, 2.9, 3.1);
        var split = Assert.Single(result.SplitPoints);
        Assert.InRange(split.TotalSeconds, 1.0, 2.0);
        Assert.NotEmpty(result.WaveformPeaks);
    }

    private static void WriteToneSilenceTone(string path)
    {
        const short channels = 1;
        const short bitsPerSample = 16;
        var frames = SampleRate * 3;
        var dataSize = frames * channels * bitsPerSample / 8;

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var w = new BinaryWriter(fs);
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataSize);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write(channels);
        w.Write(SampleRate);
        w.Write(SampleRate * channels * bitsPerSample / 8);
        w.Write((short)(channels * bitsPerSample / 8));
        w.Write(bitsPerSample);
        w.Write("data"u8.ToArray());
        w.Write(dataSize);

        for (var i = 0; i < frames; i++)
        {
            var silent = i >= SampleRate && i < SampleRate * 2;
            w.Write(silent ? (short)0 : (short)(Math.Sin(2 * Math.PI * 440.0 * i / SampleRate) * 0.5 * short.MaxValue));
        }
    }
}
