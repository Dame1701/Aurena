// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Audio.Pcm;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Audio;

// Turning the output device down is the second thing Aurena does that reaches outside itself: the level
// belongs to the whole machine, every other application hears it, and nothing puts it back if the process
// dies. These pin the bargain — that leaving the mode leaves the machine as it was found, and that a run
// which never got to finish is put right by the next one.
public sealed class DeviceVolumeRestoreTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeOutputControl _output = new();

    private AudioOutputCoordinator CreateCoordinator(
        AudioOutputSettings settings, FakeOutputDeviceVolume volume, FakeOutputDeviceRate? device = null)
    {
        _output.OutputFormat = PcmFormat.StereoFloat(44100);
        return new AudioOutputCoordinator(
            _bus, _output, settings, device ?? new FakeOutputDeviceRate(44100), volume,
            NullLogger<AudioOutputCoordinator>.Instance);
    }

    private static AudioOutputSettings BitPerfect() => new() { OutputRate = AudioOutputSettings.BitPerfect };

    [Fact]
    public void SwitchingTheModeOff_PutsTheDevicesVolumeBack()
    {
        // The promise the whole feature rests on. Somebody who turns bit-perfect output on, drags the
        // fader, and turns it off again must not be left with a machine that is quietly turned down.
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.8f);
        using var _ = CreateCoordinator(BitPerfect(), volume);

        volume.TrySetVolume(0.2f);
        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.Equal(0.8f, volume.Level, 3);
    }

    [Fact]
    public void TakingTheDevicesVolume_RecordsWhatItWasOn_SoACrashCanBeUndone()
    {
        // In-memory is not enough: the process that owes the level back is the one that may not get to
        // give it. The recorded number is what survives to the next run.
        var settings = BitPerfect();
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.65f);
        using var _ = CreateCoordinator(settings, volume);

        volume.TrySetVolume(0.3f);
        _bus.Publish(new VolumeChangedEvent(0.3f, false, AudioVolumeSource.Device));

        Assert.Equal(0.65f, settings.DeviceVolumeBeforeAurena, 3);
        Assert.Equal(0.65f, _bus.Published.OfType<DeviceVolumeRestorePointChangedEvent>()
            .Last().LevelBeforeAurena);
    }

    [Fact]
    public void GivingItBack_ClearsTheRecord_SoTheNextRunDoesNotUndoTheUsersOwnChoice()
    {
        // A stale restore point is worse than none: the next launch would reach out and change a level the
        // user has since set themselves.
        var settings = BitPerfect();
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.65f);
        using var _ = CreateCoordinator(settings, volume);

        volume.TrySetVolume(0.3f);
        _bus.Publish(new VolumeChangedEvent(0.3f, false, AudioVolumeSource.Device));
        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.True(settings.DeviceVolumeBeforeAurena < 0f);
        Assert.Null(_bus.Published.OfType<DeviceVolumeRestorePointChangedEvent>().Last().LevelBeforeAurena);
    }

    [Fact]
    public void AtStartup_ALevelLeftBehindByAPreviousRunIsPutBack()
    {
        // The crash case, which is the only reason the level is written down at all.
        var settings = new AudioOutputSettings { DeviceVolumeBeforeAurena = 0.9f };
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.2f);

        using var _ = CreateCoordinator(settings, volume);

        Assert.Equal(0.9f, volume.Level, 3);
        Assert.True(settings.DeviceVolumeBeforeAurena < 0f);
    }

    [Fact]
    public void AtStartup_NothingRecordedMeansTheDeviceIsLeftAlone()
    {
        // The ordinary case, and the one it would be worst to get wrong: an untouched machine must not be
        // reached into on every launch.
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.45f);

        using var _ = CreateCoordinator(new AudioOutputSettings(), volume);

        Assert.Equal(0, volume.RestoreCount);
        Assert.Equal(0.45f, volume.Level, 3);
    }

    [Fact]
    public void TheModeReportsWhoseVolumeTheFaderIsOn()
    {
        // The transport greys the fader or renames it from this, so it has to travel with the mode rather
        // than be worked out again at the other end.
        var volume = new FakeOutputDeviceVolume(hasControl: true);
        using var _ = CreateCoordinator(BitPerfect(), volume);

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));

        Assert.Equal(AudioVolumeSource.Device,
            _bus.Published.OfType<AudioOutputFormatChangedEvent>().Last().VolumeSource);
    }

    [Fact]
    public void TakingSoleUseOfTheDevice_IsAnnounced_EvenThoughNeitherTheRateNorTheChainMoved()
    {
        // The bug this guards: the announcement used to be made only when the device's RATE changed, and
        // switching exclusive control on changes neither the rate nor the pipeline — so the fader was
        // handed the device's volume and nothing ever told the transport. It stayed greyed out.
        var volume = new FakeOutputDeviceVolume(hasControl: true);
        var settings = BitPerfect();
        using var _ = CreateCoordinator(settings, volume);

        var before = _bus.Published.OfType<AudioOutputFormatChangedEvent>().Count();
        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));

        Assert.True(_bus.Published.OfType<AudioOutputFormatChangedEvent>().Count() > before,
            "turning exclusive control on must republish — nothing else tells the transport");
    }

    [Fact]
    public void AnUnchangedOutputIsNotAnnouncedTwice()
    {
        // The hang. The editor's rate picker binds two-way to a list this announcement refreshes, so a
        // ComboBox reacting to its own items being raised writes its selection back, which publishes a
        // settings change, which lands here again. Announcing unconditionally closed that circuit — the
        // log showed hundreds of settings changes a second and the window stopped responding.
        var settings = BitPerfect();
        using var _ = CreateCoordinator(settings, new FakeOutputDeviceVolume(hasControl: true));

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));
        var after = _bus.Published.OfType<AudioOutputFormatChangedEvent>().Count();

        // The same settings again: nothing about the output has changed, so there is nothing to say.
        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));

        Assert.Equal(after, _bus.Published.OfType<AudioOutputFormatChangedEvent>().Count());
    }

    [Fact]
    public void TakingAndGivingBackTheDevice_EachReopensTheSink()
    {
        // The silence. Taking a device under hog mode moves the system's default output off it, so a sink
        // that resolved "the default" when it opened is now pointed at a different device or none —
        // gst_osx_audio_ring_buffer_open_device() failing, and no sound at all. The sink has to be
        // re-opened so it picks up the pin; and again on release, so it stops being pinned to a device the
        // user may unplug.
        var volume = new FakeOutputDeviceVolume(hasControl: true);
        var device = new FakeOutputDeviceRate(44100, rateControl: AudioDeviceRateControl.SetsRateDirectly);
        _output.OutputFormat = PcmFormat.StereoFloat(44100);
        using var _ = new AudioOutputCoordinator(
            _bus, _output, BitPerfect(), device, volume, NullLogger<AudioOutputCoordinator>.Instance);

        var beforeTaking = _output.Reopened;
        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));
        var afterTaking = _output.Reopened;

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.FollowDevice, TakesExclusiveControl: false));

        Assert.True(afterTaking > beforeTaking, "taking the device must re-open the sink onto it");
        Assert.True(_output.Reopened > afterTaking, "giving it back must re-open the sink off it");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TogglingSoleUse_FlipsTheReportedOutcome_EveryTime(bool startHeld)
    {
        // The strip's word is the claim the whole mode rests on, so it has to follow the switch on every
        // flip rather than most of them. Driven from both starting states because a stuck announcement
        // shows up as the second toggle doing nothing, not the first.
        var device = new FakeOutputDeviceRate(44100, rateControl: AudioDeviceRateControl.SetsRateDirectly);
        _output.OutputFormat = PcmFormat.StereoFloat(44100);
        _output.BusFormat = PcmFormat.StereoFloat(44100);
        using var _ = new AudioOutputCoordinator(
            _bus, _output, BitPerfect(), device, new FakeOutputDeviceVolume(hasControl: true),
            NullLogger<AudioOutputCoordinator>.Instance);

        var seen = new List<BitPerfectState>();
        foreach (var exclusive in new[] { startHeld, !startHeld, startHeld, !startHeld })
        {
            _bus.Publish(new AudioOutputSettingsChangedEvent(AudioOutputSettings.BitPerfect, exclusive));
            seen.Add(_bus.Published.OfType<AudioOutputFormatChangedEvent>().Last().BitPerfect);
        }

        Assert.Equal(
        [
            startHeld ? BitPerfectState.BitPerfect : BitPerfectState.Unaltered,
            startHeld ? BitPerfectState.Unaltered : BitPerfectState.BitPerfect,
            startHeld ? BitPerfectState.BitPerfect : BitPerfectState.Unaltered,
            startHeld ? BitPerfectState.Unaltered : BitPerfectState.BitPerfect
        ], seen);
    }

    [Fact]
    public void ThePipelineSettling_StillAnnounces_ButThroughTheLane()
    {
        // The bridge's notification arrives on whichever thread finished the rebuild, so it asks the lane
        // to announce rather than announcing itself. The round trip must not lose the announcement — and
        // it has to carry the state as it is NOW, not as it was when the rebuild started.
        var device = new FakeOutputDeviceRate(44100, rateControl: AudioDeviceRateControl.SetsRateDirectly);
        _output.OutputFormat = PcmFormat.StereoFloat(44100);
        _output.BusFormat = PcmFormat.StereoFloat(44100);
        using var _ = new AudioOutputCoordinator(
            _bus, _output, BitPerfect(), device, new FakeOutputDeviceVolume(hasControl: true),
            NullLogger<AudioOutputCoordinator>.Instance);

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));
        Assert.Equal(BitPerfectState.BitPerfect,
            _bus.Published.OfType<AudioOutputFormatChangedEvent>().Last().BitPerfect);

        // The pipeline settles at a different rate: a real change, so it has to be announced.
        _output.RaiseFormatChanged(PcmFormat.StereoFloat(96000));

        var last = _bus.Published.OfType<AudioOutputFormatChangedEvent>().Last();
        Assert.Equal(96000, last.OutputFormat.SampleRate);
    }

    [Fact]
    public void ADeviceWithNoVolumeOfItsOwnIsReportedAsSuch()
    {
        using var _ = CreateCoordinator(BitPerfect(), new FakeOutputDeviceVolume(hasControl: false));

        _bus.Publish(new AudioOutputSettingsChangedEvent(
            AudioOutputSettings.BitPerfect, TakesExclusiveControl: true));

        Assert.Equal(AudioVolumeSource.None,
            _bus.Published.OfType<AudioOutputFormatChangedEvent>().Last().VolumeSource);
    }

    [Fact]
    public void MovingTheHoldToANewDevice_PutsTheOldOnesVolumeBack()
    {
        // Following a device that has just been plugged in means letting go of the one being held — and a
        // device let go of is owed its level back, exactly as it is when the mode is switched off. Without
        // this the monitor going in leaves the DAC turned down, and the record of what it was on is
        // overwritten by the first write to the new device, so nothing can put it right afterwards.
        var device = new FakeOutputDeviceRate(44100, deviceId: "dac");
        var volume = new FakeOutputDeviceVolume(hasControl: true, level: 0.9f);
        using var _ = CreateCoordinator(
            new AudioOutputSettings { OutputRate = AudioOutputSettings.BitPerfect, TakesExclusiveControl = true },
            volume, device);

        volume.TrySetVolume(0.25f);
        device.ReportDeviceArrivedWhileHeld("monitor", 44100);

        Assert.Equal(0.9f, volume.Level, 3);
    }
}
