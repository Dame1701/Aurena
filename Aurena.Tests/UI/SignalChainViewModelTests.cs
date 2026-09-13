// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The transport's signal-chain strip: source → output, plus what the chain does in between. These assert
// the shorthand it renders for each kind of source, that it flags a resample only when one is really
// happening, and that a report is only ever shown against the track it was made for.
public sealed class SignalChainViewModelTests
{
    // The strip only reads the source label off the gains event, so the curve itself is irrelevant — flat.
    private static readonly ImmutableArray<double> Flat = ImmutableArray.Create(new double[10]);
    private readonly SyncBus _bus = new();

    private SignalChainViewModel CreateViewModel(AudioOutputSettings? settings = null, int deviceRate = 0)
        => new(_bus, new ImmediateDispatcher(), settings ?? new AudioOutputSettings(), new FakeOutputDeviceRate(deviceRate));

    private FakeTrack PlayTrack()
    {
        var track = new FakeTrack();
        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = [track]
        }, 0);
        return track;
    }

    // ── Source shorthand ──────────────────────────────────────────────────────

    [Fact]
    public void LosslessSource_ShowsItsRateAndBitDepth()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();

        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        Assert.Equal("FLAC", vm.SourceCodec);
        Assert.Equal("44.1", vm.SourceRate);
        Assert.Equal("16", vm.SourceDepth);
    }

    [Fact]
    public void LossySource_OmitsTheBitDepthItDoesNotHave()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();

        // A probed MP3 reports no depth: it is not quantised to one, so printing "/0" would be a lie.
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("MP3", 44100, 0, 2)));

        Assert.Equal("MP3", vm.SourceCodec);
        Assert.Equal("44.1", vm.SourceRate);
        Assert.False(vm.HasSourceDepth);
    }

    [Fact]
    public void SynthesisedSource_ShowsOnlyItsFormat()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();

        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, AudioSourceFormat.Synthesised("SID", 2)));

        Assert.Equal("SID", vm.SourceCodec);
        Assert.False(vm.HasSourceRate);
        Assert.False(vm.HasSourceDepth);
    }

    [Fact]
    public void UnreadableSource_LeavesTheSourceEndBlank()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        // The engine could not tell what this one is — an honest "nothing", not the previous track's answer.
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, null));

        Assert.False(vm.HasSource);
    }

    // ── Track identity ────────────────────────────────────────────────────────

    [Fact]
    public void SourceReportedForAnotherTrack_IsNotShown()
    {
        var vm = CreateViewModel();
        PlayTrack();

        // A probe that finished after the user skipped past its track: its answer describes a track that is
        // no longer playing, so it must never reach the strip.
        _bus.Publish(new PlayingSourceFormatChangedEvent(TrackId.Generate(), new AudioSourceFormat("FLAC", 44100, 16, 2)));

        Assert.False(vm.HasSource);
    }

    [Fact]
    public void APreloadReportForTheNextTrack_DoesNotBlankThePlayingTrack()
    {
        var vm = CreateViewModel();
        var playing = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(playing.Id, new AudioSourceFormat("MP3", 44100, 0, 2)));

        // The engine preloads the next track for a gapless/crossfade advance, which reports that track's
        // source while this one is still playing. It describes a track that has not started yet.
        _bus.Publish(new PlayingSourceFormatChangedEvent(TrackId.Generate(),
            new AudioSourceFormat("FLAC", 96000, 24, 2)));

        Assert.Equal("MP3", vm.SourceCodec);
        Assert.Equal("44.1", vm.SourceRate);
    }

    [Fact]
    public void SourceReportedBeforeTheTrackChangeArrives_IsShownOnceItDoes()
    {
        var vm = CreateViewModel();
        var track = new FakeTrack();

        // The retro engine reports on its load path, which can beat the track change to this subscriber.
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, AudioSourceFormat.Synthesised("MOD", 2)));
        Assert.False(vm.HasSource);

        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = [track]
        }, 0);

        Assert.Equal("MOD", vm.SourceCodec);
    }

    // Skipping to a track opens a gap: the engine only learns what the file is once its pipeline prerolls,
    // which is after the track change reaches here. Clearing the readout for that gap makes it blink to a
    // dash and back on every skip — the flick reported in the Output editor's "Playing" row. Hold the last
    // answer instead; it is replaced the moment the new track reports, below.
    [Fact]
    public void SkippingToATrackNothingHasReportedYet_HoldsTheLastAnswerRatherThanBlinking()
    {
        var vm = CreateViewModel();
        var first = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(first.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        PlayTrack();

        Assert.True(vm.HasSource);
        Assert.Equal("FLAC", vm.SourceCodec);
    }

    [Fact]
    public void TheHeldAnswer_IsReplacedAsSoonAsTheNewTrackReports()
    {
        var vm = CreateViewModel();
        var first = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(first.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        var next = new FakeTrack();
        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = [next]
        }, 0);
        _bus.Publish(new PlayingSourceFormatChangedEvent(next.Id, new AudioSourceFormat("MP3", 48000, 0, 2)));

        Assert.Equal("MP3", vm.SourceCodec);
        Assert.Equal("48", vm.SourceRate);
        Assert.Null(vm.SourceDepth);
    }

    // Holding is only for "no answer yet". A report that says "could not tell" (a file the pipeline could
    // not describe) is an answer, and must clear the readout rather than leave the last track's format
    // standing in for it.
    [Fact]
    public void AReportThatCouldNotTellAnything_ClearsTheHeldAnswer()
    {
        var vm = CreateViewModel();
        var first = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(first.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        var next = new FakeTrack();
        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = [next]
        }, 0);
        _bus.Publish(new PlayingSourceFormatChangedEvent(next.Id, null));

        Assert.False(vm.HasSource);
    }

    // And nothing is playing at all — the end of a queue — is not a gap to hold across.
    [Fact]
    public void WhenPlaybackStops_TheHeldAnswerIsCleared()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        _bus.PublishTrackChange(new TrackCollection
        {
            OrderedTracks = []
        }, -1);

        Assert.False(vm.HasSource);
    }

    // ── Output and resampling ─────────────────────────────────────────────────

    [Fact]
    public void Output_ShowsTheFormatTheBusAdopted_NotTheOneConfigured()
    {
        // Fixed at 48 kHz, but the bus is actually running at 96 — the pipeline's answer is the true one.
        var vm = CreateViewModel(new AudioOutputSettings { OutputRate = 48000 });

        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(96000), PcmFormat.StereoFloat(96000), 0, false));

        Assert.Equal("96", vm.OutputRate);
        Assert.Equal("32", vm.OutputDepth);
        Assert.Equal("bit float", vm.OutputDepthUnit);
    }

    [Fact]
    public void MatchingRates_AreNotFlaggedAsResampling()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 0, false));

        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        Assert.False(vm.IsResampling);
    }

    [Fact]
    public void ADifferentBusRate_FlagsResampling()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, new AudioSourceFormat("FLAC", 44100, 16, 2)));

        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(48000), PcmFormat.StereoFloat(48000), 0, false));

        Assert.True(vm.IsResampling);
    }

    [Fact]
    public void SynthesisedSource_IsNeverFlaggedAsResampling()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(96000), PcmFormat.StereoFloat(96000), 0, false));

        // A tune is rendered at the bus rate, so there is nothing to resample however high that rate is.
        _bus.Publish(new PlayingSourceFormatChangedEvent(track.Id, AudioSourceFormat.Synthesised("SID", 2)));

        Assert.False(vm.IsResampling);
    }

    // ── The device stage ──────────────────────────────────────────────────────

    [Fact]
    public void AMatchedDevice_IsNotShownAsAConversion()
    {
        var vm = CreateViewModel();

        // What leaves Aurena is what the hardware receives: there is no stage to draw.
        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(48000), PcmFormat.StereoFloat(48000), 48000, false));

        Assert.False(vm.IsDeviceConverting);
        Assert.Contains("receiving exactly what Aurena sends", vm.ChainDetail);
    }

    [Fact]
    public void ADeviceOnAnotherRate_IsShownAsTheConversionItIs()
    {
        var vm = CreateViewModel();

        // A 96 kHz output into a 48 kHz device: the OS resamples on the way out, which is precisely the
        // thing a readout stopping at Aurena's own chain would hide.
        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(96000), PcmFormat.StereoFloat(96000), 48000, false));

        Assert.True(vm.IsDeviceConverting);
        Assert.Equal("48", vm.DeviceRate);
    }

    [Fact]
    public void AnUnknownDeviceRate_ClaimsNothing()
    {
        var vm = CreateViewModel();

        // 0 is "this platform cannot say", which must never render as a rate or as a conversion.
        _bus.Publish(new AudioOutputFormatChangedEvent(PcmFormat.StereoFloat(48000), PcmFormat.StereoFloat(48000), 0, false));

        Assert.False(vm.IsDeviceConverting);
        Assert.Contains("unknown", vm.ChainDetail);
    }

    // ── Loudness ──────────────────────────────────────────────────────────────

    [Fact]
    public void AppliedGain_IsShownWithASignedDecibelFigure()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();

        _bus.Publish(new LoudnessGainAppliedEvent(track.Id, true, -6.23, LoudnessOrigin.DeepAnalysis));

        // The unit is the view's; the figure alone is what takes the accent colour.
        Assert.Equal("−6.2", vm.LoudnessGain);
    }

    [Fact]
    public void NormalisationOff_ShowsNoLoudness_EvenAtZeroGain()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();

        // 0 dB is both "switched off" and a legitimate measured result; only the first hides the readout.
        _bus.Publish(new LoudnessGainAppliedEvent(track.Id, false, 0.0, null));

        Assert.False(vm.HasLoudness);
    }

    // ── Equaliser ─────────────────────────────────────────────────────────────

    [Fact]
    public void AutoLabel_IsShownWithoutTheAutoPrefix()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Auto: Rock + Jazz"));

        Assert.Equal("Rock + Jazz", vm.EqualiserLabel);
    }

    [Fact]
    public void PresetLabel_IsShownAsIs()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));

        Assert.Equal("Rock", vm.EqualiserLabel);
    }

    [Fact]
    public void NullLabel_MeansCustomCurve()
    {
        var vm = CreateViewModel();

        _bus.Publish(new EqualiserGainsChangedEvent(Flat, null));

        Assert.Equal("Custom", vm.EqualiserLabel);
    }

    [Fact]
    public void OffLabel_TakesTheEqualiserOutOfTheChain()
    {
        var vm = CreateViewModel();
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));

        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Off"));

        Assert.False(vm.HasEqualiser);
    }

    [Fact]
    public void Oversampling_IsShownOnlyWhileTheEqualiserIsInTheChain()
    {
        var vm = CreateViewModel();

        // Reported by the pipeline rather than chosen: it turns oversampling on when the curve and the bus
        // rate between them make it worth doing, and the strip only repeats what it is told.
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));
        _bus.Publish(new AudioOutputFormatChangedEvent(
            PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 44100, true));
        Assert.True(vm.IsEqualiserOversampled);

        // Bypassed: the equaliser is out of the chain, so there is nothing being oversampled to show.
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Off"));
        Assert.False(vm.IsEqualiserOversampled);
    }

    private sealed class FakeTrack : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId { get; } = SharedTestData.Source;
        public string Name => "track";
        public int Index => 0;
        public int DiscNumber => 0;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public string FilePath => string.Empty;
        public int SubsongIndex => 0;
    }
}
