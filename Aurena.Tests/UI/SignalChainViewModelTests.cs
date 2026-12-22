// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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

    // The strip and the shared availability read-model over one bus, as the container wires them: the
    // strip asks that model what is in force rather than reading the mode itself, so a test that stubbed
    // it would be testing a wiring nothing runs.
    private SignalChainViewModel CreateViewModel(AudioOutputSettings? settings = null, int deviceRate = 0)
    {
        var outputSettings = settings ?? new AudioOutputSettings();
        return new SignalChainViewModel(
            _bus, new ImmediateDispatcher(), outputSettings, new FakeOutputDeviceRate(deviceRate),
            new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), outputSettings));
    }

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

    // ── Bit-perfect output ────────────────────────────────────────────────────
    //
    // The strip's contract is that every part of it is reported by the stage that did it, never inferred
    // from a setting. Bit-perfect output is where that contract is hardest and most worth keeping: the
    // mode takes the equaliser and the fader out of the chain and declines the loudness gain outright, so
    // a strip that went on printing an EQ curve and a dB figure would be describing a chain that is not
    // running — over the top of a marker attesting that nothing is being altered.

    [Fact]
    public void BitPerfectOutput_TakesTheEqualiserOffTheStrip()
    {
        var vm = CreateViewModel();
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));
        Assert.True(vm.HasEqualiser);

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));

        Assert.False(
            vm.HasEqualiser,
            "The strip is still showing an EQ curve in bit-perfect output, where PcmChainPlan links no "
            + "equaliser at all. The curve is remembered, not applied — printing it claims a stage that "
            + "is not in the chain, next to a marker saying nothing alters the samples.");
    }

    [Theory]
    [InlineData(BitPerfectState.BitPerfect)]
    [InlineData(BitPerfectState.Unaltered)]
    [InlineData(BitPerfectState.SystemConverting)]
    public void EveryOutcomeOfTheMode_BypassesTheEqualiser(BitPerfectState state)
    {
        // All three are the mode being ON: they differ in what the *device* did, not in what the chain
        // contains, and the chain contains no equaliser in any of them. Only Off puts it back.
        var vm = CreateViewModel();
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));

        _bus.Publish(BitPerfect(state));

        Assert.False(vm.HasEqualiser);
    }

    [Fact]
    public void LeavingBitPerfect_BringsTheCurveBack()
    {
        // The curve was never lost, only bypassed — the element rejoins the chain with the same gains, so
        // the strip has to as well rather than waiting for the next gains event to remind it.
        var vm = CreateViewModel();
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));
        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));

        _bus.Publish(BitPerfect(BitPerfectState.Off));

        Assert.True(vm.HasEqualiser);
        Assert.Equal("Rock", vm.EqualiserLabel);
    }

    [Fact]
    public void BitPerfectOutput_ShowsNoLoudnessGain()
    {
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new LoudnessGainAppliedEvent(track.Id, true, -6.23, LoudnessOrigin.DeepAnalysis));
        Assert.True(vm.HasLoudness);

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));

        Assert.False(
            vm.HasLoudness,
            "The strip is still showing a normalisation gain in bit-perfect output, where OnNeedData "
            + "forces the gain to 1 and never applies it. The coordinator still measures and still "
            + "publishes — it does not know about the mode — so the strip is the one that has to.");
    }

    [Fact]
    public void TheTooltipSaysWhyTheyAreGone_RatherThanJustLosingThem()
    {
        // Silently dropping two stages a user deliberately configured is its own kind of lie: they go
        // looking for a bug. The shorthand has no room to explain, which is what the tooltip is for.
        var vm = CreateViewModel();
        var track = PlayTrack();
        _bus.Publish(new EqualiserGainsChangedEvent(Flat, "Rock"));
        _bus.Publish(new LoudnessGainAppliedEvent(track.Id, true, -6.23, LoudnessOrigin.DeepAnalysis));

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));

        Assert.Contains("Equaliser: Rock — bypassed by bit-perfect output", vm.ChainDetail);
        Assert.Contains("Loudness: −6.2 dB measured, not applied — bit-perfect output", vm.ChainDetail);
    }

    [Fact]
    public void TwentyFourBitInThirtyTwo_ReadsAsTwentyFourBit()
    {
        // S24_32LE is 24 bits carried in four bytes, and it is what a FLAC decoder emits for a 24-bit
        // file — so it is exactly what the bus carries in bit-perfect output, where the bus format is the
        // file's own. Deriving the depth from the container width prints "32 bit" for a 24-bit file: the
        // one readout an audiophile is looking at the strip to check, wrong by a third.
        var vm = CreateViewModel();

        _bus.Publish(new AudioOutputFormatChangedEvent(
            new PcmFormat(96000, 2, PcmSampleFormat.S24_32Le),
            new PcmFormat(96000, 2, PcmSampleFormat.S24_32Le), 96000, false, BitPerfectState.BitPerfect));

        Assert.Equal("24", vm.OutputDepth);
        Assert.Equal("bit", vm.OutputDepthUnit);
    }

    [Fact]
    public void FloatOutput_StillSaysThirtyTwoBitFloat()
    {
        // The pair to the test above: the ordinary bus is 32-bit float, where 32 is the truth and the
        // "float" matters — a fix for the 24-in-32 case that narrowed this one would be a regression.
        var vm = CreateViewModel();

        _bus.Publish(new AudioOutputFormatChangedEvent(
            PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 44100, false));

        Assert.Equal("32", vm.OutputDepth);
        Assert.Equal("bit float", vm.OutputDepthUnit);
    }

    // ── The marker's word and seal ───────────────────────────────────────────
    //
    // The strip is the one place that attests rather than describes, so what it says about the mode is
    // the claim the whole feature rests on. Two properties matter and pull against each other: a listener
    // who switched bit-perfect on should see it named, and the strip must never claim the strong outcome
    // it has not reached.

    [Theory]
    [InlineData(BitPerfectState.BitPerfect)]
    [InlineData(BitPerfectState.Unaltered)]
    public void BothOutcomesThatReachedTheMode_NameIt(BitPerfectState state)
    {
        // "Unaltered" was true and said nothing about what it was about: a reader who turned bit-perfect
        // on and met a different word had to work out whether they had got it.
        var vm = CreateViewModel();

        _bus.Publish(BitPerfect(state));

        Assert.StartsWith("Bit-perfect", vm.BitPerfectLabel);
    }

    [Fact]
    public void BothReachedOutcomesNameHowTheDeviceIsHeld()
    {
        // Only one of the two used to carry a qualifier, so moving between them read as losing the word
        // rather than as changing how the device is held — and the samples leaving Aurena are the same
        // either way. Both are qualified now: the noun never changes, only the way the device is held.
        var vm = CreateViewModel();

        _bus.Publish(BitPerfect(BitPerfectState.Unaltered));
        var shared = vm.BitPerfectLabel;

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));
        var held = vm.BitPerfectLabel;

        Assert.Contains("shared", shared, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("exclusive", held, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(held, shared);
    }

    [Fact]
    public void BothReachedOutcomesWearTheSameSeal()
    {
        // The seal grades the mode, not the hold. Once both words carry their own qualifier, a seal that
        // also differed between them said the same difference a third time — and a check that came and
        // went made the shared device read as a failure rather than as a shared device.
        var vm = CreateViewModel();

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));
        var held = vm.BitPerfectIcon;

        _bus.Publish(BitPerfect(BitPerfectState.Unaltered));

        Assert.Equal(held, vm.BitPerfectIcon);
    }

    [Fact]
    public void TheRefusedOutcomeWearsADifferentSeal()
    {
        // The one distinction the seal still draws: the mode asked and the device would not move, so a
        // check there would be the badge contradicting the word beside it.
        var vm = CreateViewModel();

        _bus.Publish(BitPerfect(BitPerfectState.Unaltered));
        var reached = vm.BitPerfectIcon;

        _bus.Publish(BitPerfect(BitPerfectState.SystemConverting));

        Assert.NotEqual(reached, vm.BitPerfectIcon);
    }

    [Fact]
    public void EveryReachedOutcomeIsAccentedAndTheRefusedOneIsNot()
    {
        // The accent is what makes the claim findable at a glance. Both reached outcomes have a claim to
        // make — the chain altered nothing and the device is on the file's rate — and which of them the
        // listener is hearing is what the word is for. Only the refusal stays dim.
        var vm = CreateViewModel();

        _bus.Publish(BitPerfect(BitPerfectState.BitPerfect));
        Assert.True(vm.IsBitPerfectReached);

        _bus.Publish(BitPerfect(BitPerfectState.Unaltered));
        Assert.True(vm.HasBitPerfect);
        Assert.True(vm.IsBitPerfectReached);

        _bus.Publish(BitPerfect(BitPerfectState.SystemConverting));
        Assert.True(vm.HasBitPerfect);
        Assert.False(vm.IsBitPerfectReached);
    }

    // The mode reported at the stage that measured it, over a chain that is otherwise unremarkable.
    private static AudioOutputFormatChangedEvent BitPerfect(BitPerfectState state)
        => new(PcmFormat.StereoFloat(44100), PcmFormat.StereoFloat(44100), 44100, false, state);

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
