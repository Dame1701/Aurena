// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Engine;
using Aurena.Audio;
using Aurena.Audio.GStreamer;
using Aurena.Audio.GStreamer.Native;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace Albums.Plugin.Tests;

// A crossfade through the real bridge with two real album providers: the outgoing track and the incoming one
// must both reach the mix while the fade runs. The crossfade tests elsewhere use fake providers, so they cannot
// see a provider that stops delivering once a second pipeline is playing beside it.
public sealed class AlbumCrossfadeTests
{
    private static readonly PcmFormat BusFormat = PcmFormat.StereoFloat(44100);

    [Fact]
    public void Both_tracks_reach_the_mix_while_a_crossfade_runs()
    {
        if (!AlbumPcmProviderSourceFormatTests.GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var outgoingPath = ToneWav(440);
        var incomingPath = ToneWav(660);
        try
        {
            using var bridge = CreateBridge();
            using var outgoingProvider = new AlbumPcmProvider(outgoingPath, TimeSpan.FromSeconds(4), BusFormat, false, NullLogger.Instance);
            using var incomingProvider = new AlbumPcmProvider(incomingPath, TimeSpan.FromSeconds(4), BusFormat, false, NullLogger.Instance);
            var outgoing = new AudibleBlockCounter(outgoingProvider);
            var incoming = new AudibleBlockCounter(incomingProvider);

            bridge.SetPrimary(outgoing);
            outgoingProvider.Play();
            bridge.Play();
            Thread.Sleep(800);

            // Prerolled and waiting in the fade slot, as the engine leaves the next track.
            incomingProvider.Pause();
            Thread.Sleep(300);
            bridge.SetFade(incoming);

            // Act: what CrossfadeOrchestrator does, over one second.
            bridge.SetFactors(1f, 0f);
            incomingProvider.Play();
            outgoing.Counting = incoming.Counting = true;
            for (var step = 1; step <= 20; step++)
            {
                Thread.Sleep(50);
                var progress = step / 20f;
                bridge.SetFactors(1f - progress, progress);
            }

            outgoing.Counting = incoming.Counting = false;

            // Assert: a second of 44.1 kHz audio is dozens of decoder buffers from each.
            Assert.True(outgoing.Audible >= 10, $"the outgoing track delivered {outgoing.Audible} audible blocks during the fade");
            Assert.True(incoming.Audible >= 10, $"the incoming track delivered {incoming.Audible} audible blocks during the fade");
        }
        finally
        {
            File.Delete(outgoingPath);
            File.Delete(incomingPath);
        }
    }

    // The router only fades between tracks whose formats it can compare, and the next track has only prerolled
    // when the fade is due. Its format must be known from preroll alone, or every fade is declined.
    [Fact]
    public void A_prerolled_track_knows_its_format_before_it_plays()
    {
        if (!AlbumPcmProviderSourceFormatTests.GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Arrange
        var path = ToneWav(440);
        try
        {
            using var provider = new AlbumPcmProvider(path, TimeSpan.FromSeconds(4), BusFormat, false, NullLogger.Instance);

            // Act
            provider.Pause();
            var known = AlbumPcmProviderSourceFormatTests.WaitFor(() => provider.Format.IsValid, TimeSpan.FromSeconds(5));

            // Assert
            Assert.True(known, "the prerolled provider still reports no format");
            Assert.Equal(BusFormat, provider.Format);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static GStreamerPcmBridge CreateBridge()
    {
        var bus = new SyncBus();
        return new GStreamerPcmBridge(
            BusFormat, 0, false, new SilentSinkFactory(),
            new GStreamerEqualiserController(bus, new EqualiserSettings(), NullLogger<GStreamerEqualiserController>.Instance),
            bus, NullLogger<GStreamerPcmBridge>.Instance);
    }

    // Four seconds of a stereo 16-bit tone.
    internal static string ToneWav(double frequency)
    {
        const int rate = 44100;
        var path = Path.Combine(Path.GetTempPath(), $"aurena_fade_{Guid.NewGuid():N}.wav");
        var frames = rate * 4;
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + frames * 4);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)2);
        writer.Write(rate);
        writer.Write(rate * 4);
        writer.Write((short)4);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(frames * 4);
        for (var i = 0; i < frames; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * frequency * i / rate) * 8000);
            writer.Write(sample);
            writer.Write(sample);
        }

        return path;
    }

    // Synced like a real device, so the timeline advances at the clock's rate, and silent.
    private sealed class SilentSinkFactory : IAudioSinkFactory
    {
        public bool SupportsExclusive => false;

        public GstElement Create(string? deviceName, int exclusiveRate)
        {
            var sink = GstElement.MakeRequired("fakesink", "sink");
            sink["sync"] = true;
            sink["async"] = false;
            return sink;
        }
    }

    // Counts the non-silent blocks a provider hands the bridge while Counting is set.
    private sealed class AudibleBlockCounter(IPcmSampleProvider inner) : IPcmSampleProvider
    {
        private int _audible;

        public volatile bool Counting;

        public int Audible => Volatile.Read(ref _audible);

        public PcmFormat Format => inner.Format;

        public (byte[] Data, bool HasEnded) FillBuffer()
        {
            var result = inner.FillBuffer();
            if (Counting && result.Data.AsSpan().ContainsAnyExcept((byte)0))
            {
                Interlocked.Increment(ref _audible);
            }

            return result;
        }

        public bool TryGetPosition(out TimeSpan position, out TimeSpan duration) => inner.TryGetPosition(out position, out duration);

        public void Seek(TimeSpan target) => inner.Seek(target);

        public event EventHandler? EndReached
        {
            add => inner.EndReached += value;
            remove => inner.EndReached -= value;
        }
    }
}
