// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// Moving the audio device to the rate being sent is the one thing Aurena does that reaches outside itself:
// it changes a setting for the whole machine, every other application follows it, and nothing puts it back
// if the process dies. These pin when that is allowed to happen — and, more importantly, when it is not.
public sealed class AudioOutputDeviceDrivingTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeOutputControl _output = new();

    // The output format is set before the coordinator exists because the coordinator reconciles the device
    // as it starts: building it against a format that is about to change would have it drive the device to
    // a rate the test never meant.
    private AudioOutputCoordinator CreateCoordinator(
        AudioOutputSettings settings, FakeOutputDeviceRate device, int outputRate = 44100)
    {
        _output.OutputFormat = PcmFormat.StereoFloat(outputRate);
        return new AudioOutputCoordinator(
            _bus, _output, settings, device, NullLogger<AudioOutputCoordinator>.Instance);
    }

    private AudioOutputCoordinator CreateExclusiveCoordinator(
        AudioOutputSettings settings, FakeOutputDeviceRate device, int outputRate)
    {
        _output.OutputFormat = PcmFormat.StereoFloat(outputRate);
        return new AudioOutputCoordinator(
            _bus, _output, settings, device, NullLogger<AudioOutputCoordinator>.Instance);
    }

    private static AudioOutputSettings Settings(int outputRate, bool takesExclusiveControl = false)
        => new()
        {
            OutputRate = outputRate,
            TakesExclusiveControl = takesExclusiveControl
        };

    private void PlayATrack()
        => _bus.PublishTrackChange(new TrackCollection { OrderedTracks = [new FakeTrack()] }, 0);

    [Fact]
    public void AtStartup_AStoredRateIsAppliedWithoutWaitingForAnything()
    {
        // A rate chosen in a previous session has never been applied to this session's device. Waiting for
        // a track or a settings edit would leave the machine on the wrong rate until the user did something.
        var device = new FakeOutputDeviceRate(48000);

        _ = CreateCoordinator(Settings(96000), device, outputRate: 96000);

        Assert.Equal(96000, device.Rate);
    }

    [Fact]
    public void AskedTo_TheDeviceIsMovedToTheRateBeingSent()
    {
        // Arrange — a 96 kHz file is playing into a device sitting at 48.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(96000), device, outputRate: 96000);

        // Act
        PlayATrack();

        // Assert — the hardware is asked for 96, which is the only arrangement where nothing resamples.
        Assert.Equal([96000], device.Requested);
        Assert.Equal(96000, device.Rate);
    }

    [Fact]
    public void NotAskedTo_TheDeviceIsLeftAlone()
    {
        // The default — follow whatever the device is on. A setting that quietly reconfigured the machine
        // would be a poor default whatever it bought, so nothing happens until a rate is actually chosen.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 96000);

        PlayATrack();

        Assert.Empty(device.Requested);
        Assert.Equal(48000, device.Rate);
    }

    [Fact]
    public void BitPerfect_MovesTheDeviceToEachTracksRate()
    {
        // The whole of the mode's rate half: the file's rate reaches the hardware untouched, which means
        // the hardware has to be moved to it. The only setting that re-clocks the device between tracks.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.BitPerfect), device, outputRate: 44100);

        PlayATrack();

        Assert.Equal([44100], device.Requested);
    }

    [Fact]
    public void BitPerfect_AsksTheChainForIt()
    {
        // The rate is only half of it. A device on the file's rate with the equaliser still in the chain is
        // the arrangement this mode exists to replace, so the chain has to be told as well as the hardware.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.BitPerfect), device, outputRate: 44100);

        _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.BitPerfect, true));

        Assert.True(_output.BitPerfect);
        Assert.Equal(0, _output.PinnedRate);
    }

    [Fact]
    public void BitPerfectAndExclusive_TakesTheDeviceWhereTheRateIsAPropertyWrite()
    {
        // macOS. Matching the rate stops the device resampling, but the HAL still mixes — the system
        // volume, a notification, anything else playing — and none of that can be seen from in here. Sole
        // use is what removes them, and so what turns the claim from likely into true.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true), device, outputRate: 44100);

        PlayATrack();

        Assert.True(device.HeldExclusively);
    }

    [Fact]
    public void BitPerfectAndShared_LeavesTheDeviceToTheRestOfTheMachine()
    {
        // The other half of the bargain: the rate still follows the file, but notification sounds and
        // everything else keep working. Aurena alters nothing; it simply cannot promise that nothing did.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: false), device, outputRate: 44100);

        PlayATrack();

        Assert.False(device.HeldExclusively);
        Assert.Equal([44100], device.Requested);
    }

    [Fact]
    public void ADeviceRefusingSoleUse_KeepsPlaying()
    {
        // Something else already holds it, which is ordinary. Refusing to play would be a worse answer than
        // playing shared and saying so.
        var device = new FakeOutputDeviceRate(48000) { RefusesExclusiveUse = true };
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true), device, outputRate: 44100);

        PlayATrack();

        Assert.False(device.HeldExclusively);
        Assert.Equal([44100], device.Requested);
    }

    [Fact]
    public void GoingBackToTheDefault_GivesASoleUsedDeviceBack()
    {
        // Machine-wide state, and nothing else will hand it back: a device left hogged answers nothing else
        // until Aurena is quit.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true), device, outputRate: 44100);
        PlayATrack();

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.False(device.HeldExclusively);
    }

    // ── What the strip is allowed to claim ───────────────────────────────────

    [Fact]
    public void TheClaim_IsOnlyMadeWhenEveryStageHasConfirmedIt()
    {
        // The honesty guarantee. Sole use held, device on the file's rate, chain asked for bit-perfect:
        // only then is the word used.
        // Subscribed before the coordinator exists: it reconciles the device as it starts, and that first
        // report is the one a strip drawn before anything plays is showing.
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        var device = new FakeOutputDeviceRate(44100);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true), device, outputRate: 44100);

        PlayATrack();

        Assert.Equal(BitPerfectState.BitPerfect, reported?.BitPerfect);
    }

    [Fact]
    public void ASharedDevice_IsNeverCalledBitPerfect()
    {
        // Aurena altered nothing, and that is all it may say: the system volume and anything else playing
        // reach the hardware through the same mixer, and neither is visible from in here.
        // Subscribed before the coordinator exists: it reconciles the device as it starts, and that first
        // report is the one a strip drawn before anything plays is showing.
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        var device = new FakeOutputDeviceRate(44100);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: false), device, outputRate: 44100);

        PlayATrack();

        Assert.Equal(BitPerfectState.Unaltered, reported?.BitPerfect);
    }

    [Fact]
    public void ADeviceThatWouldNotMove_SaysTheSystemIsConverting()
    {
        // The mode's first promise has failed: the hardware is on a different rate, so the OS is resampling
        // whatever Aurena sends it. Reporting "unaltered" here would be false in the way that matters most.
        // Subscribed before the coordinator exists: it reconciles the device as it starts, and that first
        // report is the one a strip drawn before anything plays is showing.
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        var device = new FakeOutputDeviceRate(48000, accepts: false);
        _ = CreateCoordinator(
            Settings(AudioOutputSettings.BitPerfect, takesExclusiveControl: true), device, outputRate: 44100);

        PlayATrack();

        Assert.Equal(BitPerfectState.SystemConverting, reported?.BitPerfect);
    }

    [Fact]
    public void ADeviceAlreadyOnTheRate_IsNotDisturbed()
    {
        // Changing a device's rate interrupts everything playing through it, including other applications.
        // Asking for the rate it is already on would do that for nothing.
        var device = new FakeOutputDeviceRate(96000);
        _ = CreateCoordinator(Settings(96000), device, outputRate: 96000);

        PlayATrack();

        Assert.Empty(device.Requested);
    }

    [Fact]
    public void ADeviceThatRefuses_LeavesTheChainWorking()
    {
        // Built-in speakers often offer one rate and nothing else. A refusal is an ordinary answer: the OS
        // carries on converting exactly as it did before, and playback is untouched.
        var device = new FakeOutputDeviceRate(48000, accepts: false);
        _ = CreateCoordinator(Settings(44100), device, outputRate: 44100);

        PlayATrack();

        // Asked again on the track change, because a refusal is not remembered — the next track is a fresh
        // chance for a device that has since been swapped or freed up. What matters is that it stays put.
        Assert.All(device.Requested, requested => Assert.Equal(44100, requested));
        Assert.Equal(48000, device.Rate);
    }

    [Fact]
    public void TheDeviceMovingUnderUs_IsNoticedWithoutWaitingForTheNextTrack()
    {
        // Someone changes the rate in Audio MIDI Setup mid-track. Before the platform notification existed
        // this was only re-read when the next track started, so the readout sat there being wrong.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        device.ReportChange(96000);

        Assert.NotNull(reported);
        Assert.Equal(96000, reported.DeviceSampleRate);
    }

    [Fact]
    public void ChoosingARate_TheReadoutReportsTheRateTheDeviceMovedTo()
    {
        // The readout is published as the pinned rate is applied, which happens before the hardware is
        // moved — so it carried the rate the device was about to leave. The platform's own notification
        // came back and corrected it often enough to hide that, and stopped winning the race once a track
        // was playing: the readout then sat one change behind until the app was restarted.
        //
        // The fake never reports a change of its own, which is exactly that losing case.
        var device = new FakeOutputDeviceRate(44100);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 44100);
        AudioOutputFormatChangedEvent? reported = null;
        _bus.Subscribe<AudioOutputFormatChangedEvent>(e => reported = e);

        _bus.Publish(new AudioOutputSettingsChangedEvent(48000, TakesExclusiveControl: false));

        Assert.Equal(48000, device.Rate);
        Assert.NotNull(reported);
        Assert.Equal(48000, reported.DeviceSampleRate);
    }

    [Fact]
    public void TheDeviceMovingUnderUs_RePinsTheOutputWhenFollowingIt()
    {
        // The default follows the hardware, so the hardware moving is precisely the event that has to
        // re-pin the output — otherwise it silently stops following.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);

        device.ReportChange(96000);

        Assert.Equal(96000, _output.PinnedRate);
    }

    [Fact]
    public void GoingBackToFollowingTheDevice_PutsTheDeviceBack()
    {
        // The machine is not ours to leave changed. Returning to the default restores it before anything
        // else happens.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(96000), device, outputRate: 96000);

        _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.Equal(1, device.Restored);
    }

    // ── Following the device the platform now calls default ───────────────────

    [Fact]
    public void TheDefaultDeviceChanging_ReopensTheOutputSoTheSinkFollowsIt()
    {
        // The bug this exists for: unplug the monitor and audio moves to the laptop speakers, because the
        // device dying is an error the pipeline recovers from. Plug it back in and nothing fails, so
        // nothing re-opens — a sink resolves its device once and never asks again, and the music stays on
        // the speakers until Aurena is restarted.
        var device = new FakeOutputDeviceRate(48000, deviceId: "built-in");
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);

        device.ReportDeviceSwap("monitor", 48000);

        Assert.Equal(1, _output.Reopened);
    }

    [Fact]
    public void TheSameDeviceChangingItsRate_DoesNotReopenTheOutput()
    {
        // Re-opening costs a gap in whatever is playing. A rate change on the device we are already on
        // needs no new device to be resolved, so it must not buy one.
        var device = new FakeOutputDeviceRate(48000, deviceId: "built-in");
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);

        device.ReportChange(96000);

        Assert.Equal(0, _output.Reopened);
    }

    [Fact]
    public void APlatformThatCannotNameTheDevice_NeverReopensTheOutput()
    {
        // Null is "no information", not "a different device". Treating it as a change would have the
        // platforms with no query re-opening the sink on every notification, for nothing.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);

        device.ReportChange(96000);

        Assert.Equal(0, _output.Reopened);
    }

    [Fact]
    public void ADeviceSwapNoticedOnlyAtTheNextTrack_StillReopensTheOutput()
    {
        // Windows and Linux have no notification to give us, so the swap is found at the moments the
        // coordinator already re-reads the device. Late, but it is the difference between the next track
        // playing out of the monitor and it not.
        var device = new FakeOutputDeviceRate(48000, deviceId: "built-in");
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowDevice), device, outputRate: 48000);

        device.DefaultMovesSilently("monitor", 48000);
        PlayATrack();

        Assert.Equal(1, _output.Reopened);
    }

    [Fact]
    public void ADeviceSwap_IsNotMistakenForTheUserChoosingARate()
    {
        // A new device arrives running at its own rate, which is not an instruction about Aurena's. Read as
        // one, plugging a monitor in silently abandoned a pinned rate and left the picker saying it was
        // following the device.
        var device = new FakeOutputDeviceRate(48000, deviceId: "built-in");
        var settings = Settings(96000);
        _ = CreateExclusiveCoordinator(settings, device, outputRate: 96000);
        device.Requested.Clear();

        device.ReportDeviceSwap("monitor", 44100);

        Assert.Equal(96000, settings.OutputRate);
        Assert.Equal([96000], device.Requested);
    }

    // The output end of the bridge, with no GStreamer behind it.
    private sealed class FakeOutputControl : IPcmOutputControl
    {
        public PcmFormat OutputFormat { get; set; } = PcmFormat.DefaultBus;

        public PcmFormat BusFormat { get; set; } = PcmFormat.DefaultBus;

        public bool EqualiserOversampled { get; set; }

        public event Action? FormatChanged;

        public int PinnedRate { get; private set; }

        /// <summary>Every exclusive-open request, in order; 0 means "let the device go".</summary>
        public List<int> ExclusiveRequests { get; } = [];

        public void SetExclusiveOutput(int sampleRate)
        {
            ExclusiveRequests.Add(sampleRate);
            ExclusiveOutputHeld = sampleRate > 0 && !RefusesExclusiveOutput;
        }

        /// <summary>Whether the sink refuses the exclusive open, the way a device in use does.</summary>
        public bool RefusesExclusiveOutput { get; set; }

        public bool ExclusiveOutputHeld { get; private set; }

        /// <summary>How many times the sink has been asked to re-resolve the platform's default device.</summary>
        public int Reopened { get; private set; }

        public void ReopenOutputDevice() => Reopened++;

        // Mirrors the bridge: pinning a rate is what the device is then fed, and the change is announced
        // as it is applied — which is before anything has touched the hardware.
        /// <summary>Whether the chain was last asked for bit-perfect output.</summary>
        public bool BitPerfect { get; private set; }

        public void ApplyOutputSettings(int fixedOutputRate, bool bitPerfect)
        {
            if (PinnedRate == fixedOutputRate && BitPerfect == bitPerfect)
            {
                return;
            }

            PinnedRate = fixedOutputRate;
            BitPerfect = bitPerfect;
            if (fixedOutputRate > 0)
            {
                OutputFormat = PcmFormat.StereoFloat(fixedOutputRate);
            }

            FormatChanged?.Invoke();
        }

        public void RaiseFormatChanged(PcmFormat format)
        {
            OutputFormat = format;
            FormatChanged?.Invoke();
        }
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

    // ── Platforms that cannot write the device's rate ─────────────────────────

    [Fact]
    public void WhereTheRateCannotBeWritten_TheDeviceIsOpenedExclusivelyInstead()
    {
        // Windows and Linux: the shared rate belongs to the user's sound settings and no API moves it, so
        // the only route to a chosen rate is taking the device. The request goes to the sink, not the
        // device's rate property, which would silently do nothing there.
        var device = new FakeOutputDeviceRate(48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);
        _ = CreateExclusiveCoordinator(Settings(96000), device, outputRate: 96000);

        Assert.Contains(96000, _output.ExclusiveRequests);
        Assert.Empty(device.Requested);
    }

    [Fact]
    public void WhereTheRateCanBeWritten_TheDeviceIsNotTaken()
    {
        // macOS. Writing the shared rate brings every other application along rather than silencing it, so
        // taking the device would be a worse bargain for the same result.
        var device = new FakeOutputDeviceRate(48000, rateControl: AudioDeviceRateControl.SetsRateDirectly);
        _ = CreateExclusiveCoordinator(Settings(96000), device, outputRate: 96000);

        Assert.Equal([96000], device.Requested);
        Assert.DoesNotContain(96000, _output.ExclusiveRequests);
    }

    [Fact]
    public void GoingBackToTheDefault_LetsAnExclusiveDeviceGo()
    {
        // The machine is not ours to keep. Returning to the default has to release the device, or every
        // other application stays silent until Aurena is quit.
        var device = new FakeOutputDeviceRate(48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);
        _ = CreateExclusiveCoordinator(Settings(96000), device, outputRate: 96000);

        _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.Equal(0, _output.ExclusiveRequests[^1]);
    }

    [Fact]
    public void WhereThePlatformCannotChooseAtAll_NothingIsTouched()
    {
        // No exclusive path and no writable rate. A chosen rate still pins Aurena's own output — the OS
        // converts on the way out, as it always did — but nothing reaches for the hardware.
        var device = new FakeOutputDeviceRate(48000, rateControl: AudioDeviceRateControl.None);
        _ = CreateExclusiveCoordinator(Settings(96000), device, outputRate: 96000);

        Assert.Empty(device.Requested);
        Assert.DoesNotContain(96000, _output.ExclusiveRequests);
    }

    // ── Letting the user win ──────────────────────────────────────────────────

    [Fact]
    public void TheUserMovingTheDeviceElsewhere_ReleasesTheRateAurenaWasHolding()
    {
        // Changing the rate in the system's own sound settings is an instruction. Putting it straight back
        // made the control look broken, because Aurena was winning an argument the user did not know they
        // were having.
        var device = new FakeOutputDeviceRate(48000);
        var settings = Settings(96000);
        _ = CreateExclusiveCoordinator(settings, device, outputRate: 96000);
        device.Requested.Clear();

        // Someone sets it to 44.1 in Audio MIDI Setup.
        device.ReportChange(44100);

        Assert.Equal(AudioOutputSettings.FollowDevice, settings.OutputRate);
        Assert.Empty(device.Requested);
        Assert.Equal(44100, device.Rate);
    }

    [Fact]
    public void TheReleaseIsAnnounced_SoThePickerStopsSayingItIsForcingARate()
    {
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateExclusiveCoordinator(Settings(96000), device, outputRate: 96000);
        AudioOutputSettingsChangedEvent? announced = null;
        _bus.Subscribe<AudioOutputSettingsChangedEvent>(e => announced = e);

        device.ReportChange(44100);

        Assert.NotNull(announced);
        Assert.Equal(AudioOutputSettings.FollowDevice, announced.OutputRate);
    }

    [Fact]
    public void AurenasOwnChangeComingBack_IsNotMistakenForTheUsers()
    {
        // Setting the rate makes the platform report it, so every drive arrives back here as a change. It
        // matches what is being held, which is how it is told apart from someone else's.
        var device = new FakeOutputDeviceRate(48000);
        var settings = Settings(96000);
        _ = CreateExclusiveCoordinator(settings, device, outputRate: 96000);

        device.ReportChange(96000);

        Assert.Equal(96000, settings.OutputRate);
    }

    [Fact]
    public void WhereARateNeedsExclusiveAccess_NothingIsYielded()
    {
        // What is read there is the shared mix format, which Aurena never writes — so it never matches the
        // rate being held, and treating that as a fight would yield constantly and for nothing.
        var device = new FakeOutputDeviceRate(48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);
        var settings = Settings(96000);
        _ = CreateExclusiveCoordinator(settings, device, outputRate: 96000);

        device.ReportChange(44100);

        Assert.Equal(96000, settings.OutputRate);
    }

    [Fact]
    public void FollowingTheDevice_HasNothingToYield()
    {
        // The default is already doing what the user just asked for.
        var device = new FakeOutputDeviceRate(48000);
        var settings = Settings(AudioOutputSettings.FollowDevice);
        _ = CreateExclusiveCoordinator(settings, device, outputRate: 48000);

        device.ReportChange(96000);

        Assert.Equal(AudioOutputSettings.FollowDevice, settings.OutputRate);
    }
}
