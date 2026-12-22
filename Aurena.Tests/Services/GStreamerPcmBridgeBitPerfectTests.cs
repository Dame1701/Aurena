// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Testing;
using Gst;
using Microsoft.Extensions.Logging.Abstractions;
using Aurena.Audio;
using DateTime = System.DateTime;
using ElementFactory = Gst.ElementFactory;

namespace Aurena.Tests.Services;

// Bit-perfect output makes a claim — that the bytes a decoder hands over are the bytes the device receives —
// and a claim is worth exactly what proves it. Nothing else in the suite can: the chain-plan tests say which
// elements are built, the coordinator tests say what the hardware was asked for, and neither of them looks
// at a single sample.
//
// So these run the real pipeline with a counting sink in place of the audio device, push a known pattern in
// and compare what comes out byte for byte. A fake sink rather than the platform's own, for two reasons: it
// needs no audio hardware, so this proves the same thing on a headless agent as on a desk; and it accepts
// any caps, which means nothing downstream is quietly forcing a conversion the test would then credit to
// the mode.
//
// The last test is the one that keeps the others honest. Same bytes, same sink, ordinary output — and the
// bytes come back different, because audioconvert has converted them to suit the equaliser. Without it,
// every assertion here would still pass against a bridge that had never learned to do any of this.
public sealed class GStreamerPcmBridgeBitPerfectTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    // The spectrum element posts a message per interval of *audio*, not of wall time, so a run has to carry
    // more than one interval's worth of samples for the meter to have anything to say. 64 buffers of 64
    // frames is ~93 ms at CD rate against the bridge's 33 ms posting interval.
    private const int LongEnoughToPostLevels = 64;

    // The same span of audio at 96 kHz, which needs proportionally more of it to cross the 33 ms interval.
    private const int LongEnoughToPostLevelsAt96k = 256;

    [Fact]
    public void Sixteen_bit_stereo_reaches_the_sink_byte_for_byte()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var format = new PcmFormat(44100, 2, PcmSampleFormat.S16Le);
        var (sent, received) = PushThroughBridge(format, bitPerfect: true);

        AssertIdentical(sent, received, format);
    }

    [Fact]
    public void Twenty_four_bit_survives_with_its_bottom_bits_on()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // The width the ordinary path cannot carry without going through float first. A 24-bit sample is
        // exactly representable in float32, so a round trip would very likely come back identical anyway —
        // which is the point: "probably lossless" is what this mode exists to replace with "untouched".
        var format = new PcmFormat(96000, 2, PcmSampleFormat.S24_32Le);
        var (sent, received) = PushThroughBridge(format, bitPerfect: true);

        AssertIdentical(sent, received, format);
    }

    [Fact]
    public void A_mono_file_is_not_widened_on_its_way_out()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // The ordinary path pins channels=2 and duplicates a mono stream into both. That is a change to the
        // bytes like any other, and it shows up here as twice as many of them.
        var format = new PcmFormat(44100, 1, PcmSampleFormat.S16Le);
        var (sent, received) = PushThroughBridge(format, bitPerfect: true);

        AssertIdentical(sent, received, format);
    }

    [Fact]
    public void Six_channels_keep_all_six()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var format = new PcmFormat(48000, 6, PcmSampleFormat.S24_32Le);
        var (sent, received) = PushThroughBridge(format, bitPerfect: true);

        AssertIdentical(sent, received, format);
    }

    [Fact]
    public void Neither_the_fader_nor_the_loudness_gain_can_reach_the_samples()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // Both are declined rather than applied — the volume element is not in the chain, and OnNeedData
        // skips the software multiply. Set to values that would be unmissable if either still ran: a fifth
        // of full scale, and a halving on top of it.
        var format = new PcmFormat(44100, 2, PcmSampleFormat.S16Le);
        var (sent, received) = PushThroughBridge(
            format, bitPerfect: true, bridge =>
            {
                bridge.Volume = 0.2f;
                bridge.LoudnessGain = 0.5f;
            });

        AssertIdentical(sent, received, format);
    }

    [Fact]
    public void The_vu_tap_reads_the_samples_without_touching_them()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // The meter in the mode that has nothing in its chain. This asserts both halves in one run — the
        // tap really is producing levels, and the bytes that came out the far end are the bytes that went
        // in. Either alone would be easy to satisfy while the other was false: a probe cannot write to the
        // stream, and this is what says so rather than taking it on trust.
        var bus = new SyncBus();
        var levels = 0;
        bus.Subscribe<SpectrumLevelChangedEvent>(_ => Interlocked.Increment(ref levels));

        var format = new PcmFormat(44100, 2, PcmSampleFormat.S16Le);
        var provider = new KnownPatternProvider(format, LongEnoughToPostLevels);
        using var bridge = CreateBridge(format, bitPerfect: true, bus);
        using var capture = ByteCapture.Attach(bridge);

        bridge.SetPrimary(provider);
        bridge.Play();
        capture.WaitForAtLeast(provider.TotalBytes, Patience);
        bridge.Pause();

        Assert.True(
            Volatile.Read(ref levels) > 0,
            "The VU tap posted no levels, so the bars would sit still through a bit-perfect track. A tap "
            + "that is present and silent is worse than one that is absent and explained.");

        AssertIdentical(provider.Sent, capture.Bytes, format);
    }

    [Fact]
    public void A_width_the_element_could_never_read_still_moves_the_meter()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // 24-bit-in-32 is what a FLAC decoder emits for a 24-bit file, and it is the one common format the
        // spectrum element's pad template leaves out — so for as long as the meter was an element in the
        // chain, a 24-bit FLAC played with the bars sitting still. A probe takes no part in negotiation and
        // reads whatever the bus carries, which is the whole reason for moving the analysis out of the
        // chain: the meter works here, and the bytes are still untouched.
        var bus = new SyncBus();
        var levels = 0;
        bus.Subscribe<SpectrumLevelChangedEvent>(_ => Interlocked.Increment(ref levels));

        var format = new PcmFormat(96000, 2, PcmSampleFormat.S24_32Le);
        var provider = new KnownPatternProvider(format, LongEnoughToPostLevelsAt96k);
        using var bridge = CreateBridge(format, bitPerfect: true, bus);
        using var capture = ByteCapture.Attach(bridge);

        bridge.SetPrimary(provider);
        bridge.Play();
        capture.WaitForAtLeast(provider.TotalBytes, Patience);
        bridge.Pause();

        Assert.True(
            Volatile.Read(ref levels) > 0,
            "No band levels arrived for a 24-bit-in-32 stream, so the meter is dead for every 24-bit FLAC "
            + "in the library. Reading a format the spectrum element's pad template never listed is what "
            + "the pad probe exists for.");

        AssertIdentical(provider.Sent, capture.Bytes, format);
    }

    [Fact]
    public void The_ordinary_chain_can_reach_the_same_bytes()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        // The control, and the pair to the test above it. Same pattern, same sink, same fader setting —
        // the only difference is the mode, and in the ordinary one the volume element is in the chain and
        // the bytes come back attenuated. If this ever starts passing, the tests above have stopped being
        // able to tell the two paths apart and are proving nothing.
        //
        // Deliberately NOT a flat equaliser: measured here, equalizer-10bands at 0 dB negotiates S16
        // straight through and returns the bytes untouched, so a chain that merely *contains* it does not
        // discriminate. Something that certainly acts is what a control needs.
        var format = new PcmFormat(44100, 2, PcmSampleFormat.S16Le);
        var (sent, received) = PushThroughBridge(
            format, bitPerfect: false, bridge => bridge.Volume = 0.2f);

        Assert.False(
            received.Count >= sent.Length && received.Take(sent.Length).SequenceEqual(sent),
            "The ordinary chain returned the pushed bytes unchanged with the fader at a fifth of full "
            + "scale. Either the volume element has left the chain, or this test can no longer tell the "
            + "bit-perfect path from the ordinary one — and the tests above it are then worthless.");
    }

    private static void AssertIdentical(byte[] sent, IReadOnlyList<byte> received, PcmFormat format)
    {
        Assert.True(
            received.Count >= sent.Length,
            $"Only {received.Count} of {sent.Length} bytes reached the sink in {format}. Bit-perfect output "
            + "links the appsrc straight to the sink, so every byte pushed should arrive.");

        var arrived = received.Take(sent.Length).ToArray();
        var firstDifference = FirstDifference(sent, arrived);
        if (firstDifference < 0)
        {
            return;
        }

        // Built only once there is something to report: Assert.True evaluates its message eagerly, so a
        // string that indexes the difference would throw on the passing path instead of asserting on it.
        Assert.Fail(
            $"Byte {firstDifference} of {sent.Length} changed on its way to the sink in {format}: sent "
            + $"0x{sent[firstDifference]:X2}, received 0x{arrived[firstDifference]:X2}. Something in the "
            + "chain is altering samples that bit-perfect output promises to leave alone.");
    }

    private static int FirstDifference(byte[] expected, byte[] actual)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                return i;
            }
        }

        return -1;
    }

    // Run one pattern through a real pipeline and hand back both ends of the journey.
    private static (byte[] Sent, IReadOnlyList<byte> Received) PushThroughBridge(
        PcmFormat format, bool bitPerfect, Action<GStreamerPcmBridge>? configure = null)
    {
        var provider = new KnownPatternProvider(format);
        using var bridge = CreateBridge(format, bitPerfect);
        using var capture = ByteCapture.Attach(bridge);

        bridge.SetPrimary(provider);
        configure?.Invoke(bridge);
        bridge.Play();

        // The pattern is finite, so "all of it arrived" is a real finish line rather than a guessed wait.
        capture.WaitForAtLeast(provider.TotalBytes, Patience);
        bridge.Pause();

        return (provider.Sent, capture.Bytes);
    }

    private static Bin Pipeline(GStreamerPcmBridge bridge)
        => (Bin)typeof(GStreamerPcmBridge)
            .GetField("_pipeline", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(bridge)!;

    private static GStreamerPcmBridge CreateBridge(
        PcmFormat busFormat, bool bitPerfect, SyncBus? messageBus = null)
    {
        var bus = messageBus ?? new SyncBus();
        var equaliserController = new GStreamerEqualiserController(
            bus, new EqualiserSettings(), NullLogger<GStreamerEqualiserController>.Instance);

        return new GStreamerPcmBridge(
            busFormat,
            fixedOutputRate: 0,
            bitPerfect,
            new CapturingSinkFactory(),
            equaliserController,
            bus,
            NullLogger<GStreamerPcmBridge>.Instance);
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("appsrc", "probe") is not null
                   && ElementFactory.Make("fakesink", "probe-sink") is not null;
        }
        catch
        {
            return false;
        }
    }

    // A sink that takes anything and goes nowhere. Named as the bridge names its sink, because that is how
    // the bridge finds it to swap — and how the capture below finds it to listen.
    private sealed class CapturingSinkFactory : IAudioSinkFactory
    {
        public bool SupportsExclusive => false;

        public Element Create(string? deviceName, int exclusiveRate)
        {
            var sink = ElementFactory.Make("fakesink", GStreamerNames.Elements.Sink)
                       ?? throw new InvalidOperationException("Failed to create fakesink element");

            // Free-running: a test should not wait out the real duration of the audio it pushed, and there
            // is no device here whose clock would mean anything.
            sink["sync"] = false;
            sink["async"] = false;
            return sink;
        }
    }

    // Every byte that reached the sink, in order. A pad probe rather than a signal, so it sees the buffers
    // themselves rather than anything an element chose to report about them.
    private sealed class ByteCapture : IDisposable
    {
        private readonly List<byte> _bytes = [];
        private readonly Lock _lock = new();
        private readonly Pad _pad;
        private readonly PadProbeCallback _probe; // held so the GC cannot collect the native callback
        private readonly ulong _probeId;

        private ByteCapture(Pad pad)
        {
            _pad = pad;
            _probe = OnBuffer;
            _probeId = pad.AddProbe(PadProbeType.Buffer, _probe);
        }

        public IReadOnlyList<byte> Bytes
        {
            get
            {
                lock (_lock)
                {
                    return _bytes.ToArray();
                }
            }
        }

        public void Dispose() => _pad.RemoveProbe(_probeId);

        // The bridge deliberately exposes no handle on its pipeline — nothing in production needs one — so
        // the test reaches for the field and then finds the sink by its own name through the normal API.
        public static ByteCapture Attach(GStreamerPcmBridge bridge)
        {
            var pipeline = Pipeline(bridge);
                return new ByteCapture(pipeline.GetByName(GStreamerNames.Elements.Sink).GetStaticPad("sink"));
        }

        public void WaitForAtLeast(int byteCount, TimeSpan patience)
        {
            var deadline = DateTime.UtcNow + patience;
            while (DateTime.UtcNow < deadline)
            {
                lock (_lock)
                {
                    if (_bytes.Count >= byteCount)
                    {
                        return;
                    }
                }

                Thread.Sleep(10);
            }
        }

        // Runs on the GStreamer streaming thread; must never throw into the native frame.
        private PadProbeReturn OnBuffer(Pad pad, PadProbeInfo info)
        {
            try
            {
                // Disposed, not just dropped: an undisposed buffer wrapper is collected by
                // ~MiniObject, which schedules a GLib timeout to unref it on the main loop rather than
                // unrefing on the finalizer thread. At this rate that floods the loop the pipeline's bus
                // is dispatched on, and the test host aborts inside gobject.
                using var buffer = info.Buffer;
                if (buffer is not null && buffer.Map(out var map, MapFlags.Read))
                {
                    var copy = new byte[map.Size];
                    map.Data.CopyTo(copy, 0);
                    buffer.Unmap(map);

                    lock (_lock)
                    {
                        _bytes.AddRange(copy);
                    }
                }
            }
            catch
            {
                /* a probe that trips must not take the pipeline down */
            }

            return PadProbeReturn.Ok;
        }
    }

    // A fixed, deterministic, never-silent pattern in whatever shape it is asked for. Deliberately not a
    // tone: a byte sequence that never repeats within the run means a comparison cannot accidentally pass
    // against a stream that has been shifted, truncated, or had a channel duplicated into it.
    private sealed class KnownPatternProvider : IPcmSampleProvider
    {
        private const int FramesPerBuffer = 64;

        private readonly byte[] _pattern;
        private int _offset;

        public KnownPatternProvider(PcmFormat format, int buffers = 8)
        {
            Format = format;
            TotalBytes = buffers * FramesPerBuffer * format.BytesPerFrame;

            // A 16-bit LCG: no byte value is silence, no 4-byte window repeats inside a run this length, and
            // it is the same sequence on every platform and every run.
            _pattern = new byte[TotalBytes];
            var state = 0x2545u;
            for (var i = 0; i < _pattern.Length; i++)
            {
                state = (state * 1103515245u + 12345u) & 0xFFFFu;
                _pattern[i] = (byte)((state >> 5) | 1);
            }
        }

        public int TotalBytes { get; }

        public byte[] Sent => _pattern;

        public PcmFormat Format { get; }

        public event EventHandler? EndReached;

        public (byte[] Data, bool HasEnded) FillBuffer()
        {
            if (_offset >= _pattern.Length)
            {
                EndReached?.Invoke(this, EventArgs.Empty);
                return ([], true);
            }

            var take = Math.Min(FramesPerBuffer * Format.BytesPerFrame, _pattern.Length - _offset);
            var block = _pattern.AsSpan(_offset, take).ToArray();
            _offset += take;
            return (block, _offset >= _pattern.Length);
        }

        public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
        {
            duration = TimeSpan.Zero;
            position = TimeSpan.Zero;
            return false;
        }

        public void Seek(TimeSpan target)
        {
        }
    }
}
