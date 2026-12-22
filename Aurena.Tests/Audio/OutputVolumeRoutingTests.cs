// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Services;
using NSubstitute;

namespace Aurena.Tests.Audio;

// Whose volume the fader moves. Bit-perfect output takes Aurena's own out of the chain and, where it holds
// the device, locks the system's slider out too — so without this the only way to change the level is to
// leave the mode, set it, and come back. The device's own control is the way out, and these pin that it is
// reached only when it exists, that Aurena's own level survives the detour, and that a device with nothing
// to offer is reported as such rather than silently doing nothing.
public sealed class OutputVolumeRoutingTests
{
    private readonly IMediaPlayerEngine _engine = Substitute.For<IMediaPlayerEngine>();

    private static AudioOutputSettings BitPerfect() => new() { OutputRate = AudioOutputSettings.BitPerfect };

    private OutputVolumeController Create(IOutputDeviceVolume device, AudioOutputSettings? settings = null)
        => new(_engine, device, settings ?? new AudioOutputSettings());

    [Fact]
    public void Ordinarily_TheFaderIsAurenasOwn()
    {
        var device = new FakeOutputDeviceVolume(hasControl: true);
        var controller = Create(device);

        controller.Volume = 0.4f;

        Assert.Equal(AudioVolumeSource.App, controller.Source);
        Assert.Empty(device.Requested);
        _engine.Received().Volume = 0.4f;
    }

    [Fact]
    public void InBitPerfect_TheFaderMovesTheDeviceInstead()
    {
        // The whole point: the mode leaves the samples alone, so the level has to be changed somewhere
        // that is not the samples.
        var device = new FakeOutputDeviceVolume(hasControl: true, level: 0.8f);
        var controller = Create(device, BitPerfect());

        controller.Volume = 0.25f;

        Assert.Equal(AudioVolumeSource.Device, controller.Source);
        Assert.Equal(0.25f, device.Level, 3);
    }

    [Fact]
    public void InBitPerfect_ReadingTheFaderAsksTheDevice_NotAurenasRememberedLevel()
    {
        // The two levels are unrelated numbers. A fader that kept showing Aurena's own would be wrong from
        // the moment the mode engaged, and its first touch would jump the device to a level nobody chose.
        _engine.Volume.Returns(1f);
        var device = new FakeOutputDeviceVolume(hasControl: true, level: 0.3f);

        Assert.Equal(0.3f, Create(device, BitPerfect()).Volume, 3);
    }

    [Fact]
    public void InBitPerfect_AurenasOwnLevelIsKeptForWhenTheModeIsSwitchedOff()
    {
        // Driving the device must not cost the user the level they had. Switching the mode off should give
        // back the fader where they left it, not wherever the DAC happened to be.
        _engine.Volume.Returns(0.6f);
        var device = new FakeOutputDeviceVolume(hasControl: true, level: 0.9f);
        var settings = BitPerfect();
        var controller = Create(device, settings);

        controller.Volume = 0.2f;
        settings.OutputRate = AudioOutputSettings.FollowDevice;

        Assert.Equal(AudioVolumeSource.App, controller.Source);
        Assert.Equal(0.6f, controller.Volume, 3);
    }

    [Fact]
    public void InBitPerfect_ADeviceWithNoControlLeavesTheFaderWithNothingToMove()
    {
        // A fixed-line-out DAC. Saying so is the point — a fader that slides and changes nothing is the
        // loudest untruth in the app.
        var controller = Create(new FakeOutputDeviceVolume(hasControl: false), BitPerfect());

        Assert.Equal(AudioVolumeSource.None, controller.Source);
    }

    [Fact]
    public void ADeviceThatRefusesTheWrite_FallsBackRatherThanSwallowingIt()
    {
        // A device can report a volume it will not let anyone change. The level still has to land
        // somewhere, or the mode being switched off would restore a level the user never set.
        var device = new FakeOutputDeviceVolume(hasControl: true) { RefusesWrites = true };

        Create(device, BitPerfect()).Volume = 0.15f;

        _engine.Received().Volume = 0.15f;
    }

    [Fact]
    public void InBitPerfect_MuteUsesTheDevicesOwn()
    {
        var device = new FakeOutputDeviceVolume(hasControl: true);
        var controller = Create(device, BitPerfect());

        controller.IsMuted = true;

        Assert.True(device.Muted);
        Assert.True(controller.IsMuted);
    }

    [Fact]
    public void InBitPerfect_ADeviceWithAVolumeButNoMute_FallsBackToAurenas()
    {
        // The two controls are separate properties and a device can have one without the other.
        var device = new FakeOutputDeviceVolume(hasControl: true) { HasMute = false };

        Create(device, BitPerfect()).IsMuted = true;

        _engine.Received().IsMuted = true;
    }

    [Fact]
    public void TheFirstWriteRemembersWhatTheDeviceWasOn_AndOnlyTheFirst()
    {
        // What we owe back is where the user had it, not where our previous drag left it.
        var device = new FakeOutputDeviceVolume(hasControl: true, level: 0.7f);
        var controller = Create(device, BitPerfect());

        controller.Volume = 0.3f;
        controller.Volume = 0.1f;

        Assert.Equal(0.7f, device.VolumeBeforeAurena);
    }
}
