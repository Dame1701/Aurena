// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.InteropServices;
using Aurena.Core;
using Microsoft.Extensions.Logging.Abstractions;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// The renderer is the seam that turns a synthesised tune into a WAV the shared IAudioEncoder can read — SID and
// friends are emulated in-process, so GStreamer cannot decode them at all.
//
// The load-bearing decision here is the refusal: a tune has no intrinsic length, so RetroTrack.Duration is the
// only thing that can tell the render when to stop. A Duration of 0 does not mean "short" — it means the length
// was never established (unconfigured HVSC song-lengths path, or an AY header carrying none). Rendering an
// arbitrary length instead produces a truncated or loop-padded file the user cannot detect, so the renderer
// refuses and names the cause. The tests below pin that; the actual audio path is gated behind a real fixture
// (RetroFixtureRequiredFact) so a machine without one skips rather than silently passing.
public sealed class RetroRendererTests : IDisposable
{
    private readonly string _outputPath =
        Path.Combine(Path.GetTempPath(), $"aurena-render-test-{Guid.NewGuid():N}.wav");

    public void Dispose()
    {
        if (File.Exists(_outputPath))
        {
            File.Delete(_outputPath);
        }
    }

    [Fact]
    public async Task ATuneWhoseLengthWasNeverEstablished_IsRefused()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Render(TimeSpan.Zero));
    }

    [Fact]
    public async Task ANegativeLength_IsRefusedToo()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Render(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public async Task TheRefusal_NamesTheFixableCause()
    {
        var refusal = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Render(TimeSpan.Zero));

        // The user can fix this, so the message has to say what to fix rather than just report a bad argument.
        Assert.Contains("song-lengths", refusal.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ARefusedRender_WritesNothing()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Render(TimeSpan.Zero));

        Assert.False(File.Exists(_outputPath));
    }

    [RetroFixtureRequiredFact]
    public async Task ARenderedTune_IsAWavOfTheRequestedLength()
    {
        var requested = TimeSpan.FromSeconds(5);

        await Render(requested, RetroFixtureRequiredFactAttribute.FixturePath!);

        Assert.True(File.Exists(_outputPath));

        var (sampleRate, channelCount, dataBytes) = ReadWavHeader(_outputPath);
        Assert.True(sampleRate > 0);
        Assert.True(channelCount > 0);
        Assert.True(dataBytes > 0, "the render produced no audio");

        // Never longer than asked for: the provider synthesises in whole ticks, so the final chunk overshoots
        // and has to be trimmed to the exact byte budget. Shorter is legitimate — a module that plays through
        // once genuinely ends before its stated length, unlike a SID that loops.
        // The renderer writes a 16-bit WAV, so the header's byte count is measured in that encoding.
        var rendered = PcmTiming.TimeForBytes(dataBytes, new PcmFormat(sampleRate, channelCount, PcmSampleFormat.S16Le));
        Assert.True(rendered <= requested, $"rendered {rendered} exceeds the requested {requested}");

        // A WAV of the right length can still be pure silence: agents that advertise EnableChannels start with
        // every voice muted, which is exactly how a driving-the-agent-directly bug shows up. Byte count alone
        // would not catch it.
        Assert.True(PeakAmplitude(_outputPath) > 0, "the render produced a silent WAV");
    }

    [RetroFixtureRequiredFact]
    public async Task TheDeclaredWavLength_MatchesTheBytesOnDisk()
    {
        await Render(TimeSpan.FromSeconds(3), RetroFixtureRequiredFactAttribute.FixturePath!);

        // The header's two length fields are written as zero up front and patched once the true length is
        // known, so a mismatch here means the patch never ran — the file would read as a 0-length WAV.
        var (_, _, dataBytes) = ReadWavHeader(_outputPath);
        Assert.Equal(new FileInfo(_outputPath).Length, dataBytes + 44);
    }

    private Task Render(TimeSpan duration, string filePath = "/nonexistent/tune.sid")
    {
        var renderer = new NostalgicPlayerRetroRenderer(
            new RetroAgentRegistry(),
            new RetroFormatsSettings(),
            NullLogger<NostalgicPlayerRetroRenderer>.Instance);

        return renderer.RenderAsync(filePath, 0, duration, _outputPath, null, CancellationToken.None);
    }

    private static int PeakAmplitude(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var samples = MemoryMarshal.Cast<byte, short>(bytes.AsSpan(44));

        var peak = 0;
        foreach (var sample in samples)
        {
            peak = Math.Max(peak, Math.Abs((int)sample));
        }

        return peak;
    }

    private static (int SampleRate, int ChannelCount, int DataBytes) ReadWavHeader(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);

        Assert.Equal("RIFF", new string(reader.ReadChars(4)));
        reader.ReadInt32();
        Assert.Equal("WAVE", new string(reader.ReadChars(4)));
        Assert.Equal("fmt ", new string(reader.ReadChars(4)));
        Assert.Equal(16, reader.ReadInt32());
        Assert.Equal(1, reader.ReadInt16());

        var channelCount = reader.ReadInt16();
        var sampleRate = reader.ReadInt32();
        reader.ReadInt32();
        reader.ReadInt16();
        Assert.Equal(16, reader.ReadInt16());

        Assert.Equal("data", new string(reader.ReadChars(4)));
        return (sampleRate, channelCount, reader.ReadInt32());
    }
}