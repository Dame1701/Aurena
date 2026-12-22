// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Audio;
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Testing;
using Gst;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;

namespace Aurena.Tests.Services;

// The VU meter reads a pad probe placed just upstream of the volume element, so where the user's volume is
// applied decides whether the meter shows the *track* or the *fader*. Under the old playbin engine, volume
// was playbin's own property — applied in playsink, downstream of the audio-filter bin that held the
// equaliser and the analyser — so the tap always saw the track at full scale and the bars were unaffected by
// the fader. The appsrc bridge that replaced it applied volume in software to the PCM *before* pushing it in,
// putting the fader upstream of the tap: turning the volume down dragged the bars down with it, and muting
// froze them at zero.
//
// These tests pin both halves end to end — pull the fader and watch the levels the analyser actually
// reports, then mute and watch what still reaches the sink — so neither a re-folded software multiply, a
// volume element on the wrong side of the tap, nor a fader that has stopped attenuating can go unnoticed.
// Environment-gated like the other real-GStreamer tests: no usable runtime means skip rather than fail.
public sealed class GStreamerPcmBridgeVolumeTapTests
{
    private const int SampleRate = 44100;
    private const int Channels = 2;

    // Band levels are a 0–1 map of −80…0 dBFS, so a 0.05 tolerance is 4 dB — far tighter than the 14 dB the
    // fader would move the tap by at a fifth of full volume, and loose enough for spectrum-window jitter.
    private const double Tolerance = 0.05;

    // Long enough to collect several spectrum messages at the element's 33 ms posting interval.
    private static readonly TimeSpan ObservationWindow = TimeSpan.FromMilliseconds(600);

    [Theory]
    [InlineData(0.2f)] // fader well down
    [InlineData(0f)] // muted
    public void Pulling_the_fader_down_leaves_the_spectrum_levels_alone(float loweredVolume)
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        var levels = new SpectrumLevelCollector();
        using var bridge = CreateBridge(levels.Bus);

        bridge.SetPrimary(new ToneProvider());
        bridge.Volume = 1f;
        bridge.Play();

        var atFullVolume = levels.CollectPeak(ObservationWindow);
        if (atFullVolume is null)
        {
            return; // No dataflow here (no audio device / no spectrum plugin) — skip.
        }

        bridge.Volume = loweredVolume;

        var afterFaderMove = levels.CollectPeak(ObservationWindow);

        Assert.NotNull(afterFaderMove);
        Assert.True(
            Math.Abs(afterFaderMove.Value - atFullVolume.Value) <= Tolerance,
            $"Spectrum peak moved from {atFullVolume:F3} to {afterFaderMove:F3} when the volume went from 1.0 "
            + $"to {loweredVolume}. The VU meter taps the spectrum, so the fader must sit downstream of it — "
            + "the bars show the track, not the volume setting.");
    }

    // The other half of the move: with the fader out of the PCM path it must still actually attenuate, or
    // the volume slider would silently do nothing. Silence is the format-agnostic half of that (all-zero
    // bytes are silence in both S16LE and F32LE, and the sink negotiates whichever it likes), so this pins
    // mute — which is only reachable at all if the element is in the chain and the property is being applied.
    [Fact]
    public void Muting_still_silences_what_reaches_the_sink()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        using var bridge = CreateBridge(new SyncBus());
        using var sinkAudio = SinkTap.Attach(bridge);

        bridge.SetPrimary(new ToneProvider());
        bridge.Volume = 1f;
        bridge.Play();

        if (!sinkAudio.SawAudio(ObservationWindow))
        {
            return; // No dataflow here (no audio device) — skip.
        }

        bridge.Volume = 0f;

        Assert.True(
            sinkAudio.SawOnlySilence(ObservationWindow),
            "Audio still reached the sink after the volume was muted. Moving the fader downstream of the "
            + "spectrum tap must not stop it attenuating — the meter shows the track, the sink obeys the slider.");
    }

    private static GStreamerPcmBridge CreateBridge(SyncBus bus)
    {
        var equaliserController = new GStreamerEqualiserController(
            bus,
            new EqualiserSettings(),
            NullLogger<GStreamerEqualiserController>.Instance);

        return new GStreamerPcmBridge(
            new PcmFormat(SampleRate, Channels, PcmSampleFormat.F32Le),
            fixedOutputRate: 0,
            bitPerfect: false,
            new SilentSinkFactory(),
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

    // A sink that takes anything, keeps real time, and makes no sound.
    //
    // Deliberately not the platform's own: these tests used to play a 1 kHz tone out of the speakers every
    // time the suite ran, which is how a suite teaches people not to run it. Nothing here needs the audio to
    // be audible — one half reads the analyser's published levels and the other reads a probe on the sink's
    // own pad, and neither asks the hardware anything. It also means the tests do the same thing on a
    // headless agent as on a desk.
    //
    // `sync` stays ON, unlike the free-running fakesink in the bit-perfect tests: these tests measure over
    // wall-clock windows while moving the fader between them, so the stream has to advance at the rate the
    // clock does. A free-running sink would drain minutes of tone into each 600 ms observation.
    private sealed class SilentSinkFactory : IAudioSinkFactory
    {
        public bool SupportsExclusive => false;

        // Named as the bridge names its sink, because that is how the bridge finds it to swap — and how
        // SinkTap below finds it to listen.
        public Element Create(string? deviceName, int exclusiveRate)
        {
            var sink = ElementFactory.Make("fakesink", GStreamerNames.Elements.Sink)
                       ?? throw new InvalidOperationException("Failed to create fakesink element");

            sink["sync"] = true;
            sink["async"] = false;
            return sink;
        }
    }

    // A buffer probe on the audio sink's sink pad — the last point in the chain, past the fader. The bridge
    // deliberately exposes no handle on its pipeline (nothing in production needs one), so the test reaches
    // for the field and then looks the sink up by its own element name through the normal GStreamer API.
    private sealed class SinkTap : IDisposable
    {
        // The probe fires on the streaming thread; the assertions read from the test thread.
        private readonly Lock _lock = new();
        private readonly Pad _pad;
        private readonly PadProbeCallback _probe; // held so the GC cannot collect the native callback
        private readonly ulong _probeId;
        private bool _sawAudio;
        private bool _sawBuffer;

        private SinkTap(Pad pad)
        {
            _pad = pad;
            _probe = OnBuffer;
            _probeId = pad.AddProbe(PadProbeType.Buffer, _probe);
        }

        public void Dispose()
        {
            _pad.RemoveProbe(_probeId);
        }

        public static SinkTap Attach(GStreamerPcmBridge bridge)
        {
            var pipeline = (Bin)typeof(GStreamerPcmBridge)
                .GetField("_pipeline", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(bridge)!;

            var sink = pipeline.GetByName(GStreamerNames.Elements.Sink);
            return new SinkTap(sink.GetStaticPad("sink"));
        }

        // Whether any non-silent buffer reached the sink during the window.
        public bool SawAudio(TimeSpan window)
        {
            Observe(window);
            lock (_lock)
            {
                return _sawAudio;
            }
        }

        // Whether the sink kept receiving buffers and every one of them was digital silence.
        public bool SawOnlySilence(TimeSpan window)
        {
            Observe(window);
            lock (_lock)
            {
                return _sawBuffer && !_sawAudio;
            }
        }

        // A volume change takes effect on the next buffer through the element, but buffers already past it
        // are still in flight — let those drain before taking the reading.
        private void Observe(TimeSpan window)
        {
            Thread.Sleep(100);
            lock (_lock)
            {
                _sawAudio = false;
                _sawBuffer = false;
            }

            Thread.Sleep(window);
        }

        // Runs on the GStreamer streaming thread; must never throw into the native frame.
        private PadProbeReturn OnBuffer(Pad pad, PadProbeInfo info)
        {
            try
            {
                // Disposed rather than dropped — see the note on ByteCapture in the bit-perfect tests.
                using var buffer = info.Buffer;
                if (buffer is not null && buffer.Map(out var map, MapFlags.Read))
                {
                    var audible = map.Data.Any(b => b != 0);
                    buffer.Unmap(map);

                    lock (_lock)
                    {
                        _sawBuffer = true;
                        _sawAudio |= audible;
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

    // Records the loudest band of every set of levels the bridge publishes. They arrive on the GStreamer
    // streaming thread, so the readings are taken under a lock.
    private sealed class SpectrumLevelCollector
    {
        private readonly List<float> _peaks = [];

        public SpectrumLevelCollector()
        {
            Bus.Subscribe<SpectrumLevelChangedEvent>(e =>
            {
                var peak = 0f;
                foreach (var level in e.Levels)
                {
                    peak = Math.Max(peak, level);
                }

                lock (_peaks)
                {
                    _peaks.Add(peak);
                }
            });
        }

        public SyncBus Bus { get; } = new();

        // Discard whatever was captured before now (the fader move needs a moment to reach the tap), then
        // average the peaks over the window — one message is a single FFT frame and jitters.
        public float? CollectPeak(TimeSpan window)
        {
            lock (_peaks)
            {
                _peaks.Clear();
            }

            Thread.Sleep(window);

            lock (_peaks)
            {
                return _peaks.Count == 0 ? null : _peaks.Average();
            }
        }
    }

    // A steady 1 kHz stereo tone at −30 dBFS: loud enough to sit well clear of the spectrum's −80 dB floor
    // and quiet enough not to startle anyone running the suite with speakers on.
    private sealed class ToneProvider : IPcmSampleProvider
    {
        private const double Amplitude = 0.0316; // −30 dBFS
        private const double Frequency = 1000d;
        private const int FramesPerBuffer = SampleRate / 50; // 20 ms

        private long _frame;

        public PcmFormat Format => PcmFormat.StereoFloat(SampleRate);

        public (byte[] Data, bool HasEnded) FillBuffer()
        {
            var samples = new float[FramesPerBuffer * Channels];
            for (var i = 0; i < FramesPerBuffer; i++)
            {
                var value = (float)(Math.Sin(2 * Math.PI * Frequency * _frame / SampleRate) * Amplitude);
                _frame++;

                for (var channel = 0; channel < Channels; channel++)
                {
                    samples[i * Channels + channel] = value;
                }
            }

            var data = new byte[samples.Length * sizeof(float)];
            System.Buffer.BlockCopy(samples, 0, data, 0, data.Length);
            return (data, false);
        }

        public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
        {
            position = TimeSpan.FromSeconds((double)_frame / SampleRate);
            duration = TimeSpan.Zero;
            return false;
        }

        public void Seek(TimeSpan target)
        {
        }

        public event EventHandler? EndReached
        {
            add { }
            remove { }
        }
    }
}
