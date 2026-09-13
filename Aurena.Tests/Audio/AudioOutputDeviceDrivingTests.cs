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

    private static AudioOutputSettings Settings(int outputRate)
        => new()
        {
            OutputRate = outputRate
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
    public void FollowingThePlayingFile_MovesTheDeviceToEachTracksRate()
    {
        // The bit-perfect case: the file's rate reaches the hardware untouched, which means the hardware
        // has to be moved to it. This is the only setting that re-clocks the device between tracks.
        var device = new FakeOutputDeviceRate(48000);
        _ = CreateCoordinator(Settings(AudioOutputSettings.FollowPlayingFile), device, outputRate: 44100);

        PlayATrack();

        Assert.Equal([44100], device.Requested);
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

        _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.FollowDevice));

        Assert.Equal(1, device.Restored);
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

        public void SetExclusiveOutput(int sampleRate) => ExclusiveRequests.Add(sampleRate);

        public void ApplyOutputSettings(int fixedOutputRate) => PinnedRate = fixedOutputRate;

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

        _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.FollowDevice));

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
