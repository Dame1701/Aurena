// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using ElementFactory = Gst.ElementFactory;

namespace Aurena.Tests.Services;

// Where the output rate is decided. Two rates are in play whenever the user pins one: the rate the playing
// file is in, which the bus carries because not resampling is the higher-fidelity choice, and the rate the
// device is fed, which the user fixed and which must not move however many files of other rates go past.
//
// Keeping those two apart is what stops the fight an earlier design had with itself: when the pinned rate
// was imposed at the source instead, the bus and the provider each had a claim on it, and any disagreement
// ended with the alignment path dragging the bus back and discarding the user's setting. The bus now always
// follows the source and the pin lives at the far end of the chain, so there is nothing left to disagree.
//
// Environment-gated like the other real-GStreamer tests: no usable runtime means skip rather than fail.
// Note that a usable runtime means DYLD_FALLBACK_LIBRARY_PATH pointing at GStreamer's lib directory on
// macOS — without it these skip silently, exactly as they do on a box with no GStreamer at all.
public sealed class GStreamerPcmBridgeOutputRateTests
{
    [Fact]
    public void A_pinned_output_is_not_dragged_to_the_playing_files_rate()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        PcmFormat? reported = null;
        using var bridge = CreateBridge(fixedOutputRate: 48000);
        bridge.FormatChanged += () => reported = bridge.OutputFormat;

        // A 44.1 kHz file starts playing. Its own rate is the bus's business — the output was pinned to
        // 48 kHz and the conversion into it is the bridge's job, so what reaches the device must stay 48.
        bridge.SetPrimary(new SilentProvider(PcmFormat.StereoFloat(44100)));
        bridge.Play();

        WaitFor(() => reported is not null, TimeSpan.FromSeconds(2));

        // Null means this box produced no dataflow (no audio device), so nothing was ever renegotiated.
        Assert.True(reported is null || reported.Value.SampleRate == 48000,
            $"The output moved to {reported?.SampleRate} Hz, but it was pinned to 48000 Hz.");
    }

    [Fact]
    public void With_nothing_pinned_the_output_follows_the_playing_files_rate()
    {
        if (!GStreamerAvailable())
        {
            return; // No usable GStreamer runtime in this environment — skip.
        }

        PcmFormat? reported = null;
        using var bridge = CreateBridge(fixedOutputRate: 0);
        bridge.FormatChanged += () => reported = bridge.OutputFormat;

        // The other half of the rule: with nothing pinned there is nothing to convert into, so the file's
        // own rate reaches the device and the pipeline is rebuilt around it.
        bridge.SetPrimary(new SilentProvider(PcmFormat.StereoFloat(96000)));
        bridge.Play();

        WaitFor(() => reported is not null, TimeSpan.FromSeconds(3));

        // Null means this box produced no dataflow (no audio device), so nothing was ever renegotiated.
        Assert.True(reported is null || reported.Value.SampleRate == 96000,
            $"The output settled at {reported?.SampleRate} Hz rather than the file's 96000 Hz.");
    }

    [Fact]
    public void A_pinned_rate_is_what_a_rateless_source_is_asked_to_render_at()
    {
        if (!GStreamerAvailable())
        {
            return;
        }

        using var bridge = CreateBridge(fixedOutputRate: 48000);

        // A synthesiser has no rate of its own, so it takes the one it is offered — and offering it the
        // pinned rate is what keeps a retro tune out of the resampler entirely.
        bridge.ApplyOutputSettings(fixedOutputRate: 96000, bitPerfect: false);

        Assert.Equal(96000, bridge.Requested.SampleRate);
        Assert.Equal(PcmSampleFormat.F32Le, bridge.Requested.SampleFormat);
    }

    [Fact]
    public void With_nothing_pinned_a_source_is_offered_the_rate_already_running()
    {
        if (!GStreamerAvailable())
        {
            return;
        }

        using var bridge = CreateBridge(fixedOutputRate: 44100);

        // Act — letting the pin go leaves the bus where it is, and that is what a new source is offered:
        // a starting point it is free to replace with its own rate.
        bridge.ApplyOutputSettings(fixedOutputRate: 0, bitPerfect: false);

        Assert.Equal(44100, bridge.Requested.SampleRate);
    }

    private static GStreamerPcmBridge CreateBridge(int fixedOutputRate)
    {
        var bus = new SyncBus();
        var equaliserController = new GStreamerEqualiserController(
            bus, new EqualiserSettings(), NullLogger<GStreamerEqualiserController>.Instance);

        return new GStreamerPcmBridge(
            PcmFormat.DefaultBus,
            fixedOutputRate,
            bitPerfect: false,
            new SharedAudioSinkFactory(),
            equaliserController,
            bus,
            NullLogger<GStreamerPcmBridge>.Instance);
    }

    private static void WaitFor(Func<bool> condition, TimeSpan patience)
    {
        var deadline = DateTime.UtcNow + patience;
        while (DateTime.UtcNow < deadline && !condition())
        {
            Thread.Sleep(25);
        }
    }

    private static bool GStreamerAvailable()
    {
        try
        {
            _ = new GStreamerRuntime(NullLogger<GStreamerRuntime>.Instance);
            return ElementFactory.Make("appsrc", "probe") is not null
                   && ElementFactory.Make("autoaudiosink", "probe-sink") is not null;
        }
        catch
        {
            return false;
        }
    }

    // Silence in a stated format: the bridge's rate handling reads Format and pulls buffers, and cares
    // about neither the samples nor what they sound like.
    private sealed class SilentProvider(PcmFormat format) : IPcmSampleProvider
    {
        public PcmFormat Format => format;

        public (byte[] Data, bool HasEnded) FillBuffer()
            => (new byte[format.SampleRate / 50 * format.BytesPerFrame], false);

        public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
        {
            position = TimeSpan.Zero;
            duration = TimeSpan.Zero;
            return false;
        }

        public void Seek(TimeSpan target)
        {
        }

        // CS0067: the fake feeds silence forever, so it never reaches an end to announce.
#pragma warning disable CS0067
        public event EventHandler? EndReached;
#pragma warning restore CS0067
    }
}
