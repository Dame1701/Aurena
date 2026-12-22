// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;

namespace Aurena.Tests.Core;

// One setting decides what rate the output runs at, and it is read back from a JSON file a user can edit by
// hand. These pin what each of its three kinds of value means — the default that changes nothing, the
// per-file case, and a chosen rate — and the normalisation that stops a bad stored value reaching the
// pipeline.
public class AudioOutputSettingsTests
{
    private static readonly IReadOnlyList<int> DeviceRates = [44100, 48000, 88200, 96000];

    [Fact]
    public void TheDefault_FollowsTheDeviceAndChangesNothing()
    {
        // The only value that leaves a machine-wide setting alone, which is why it is the default.
        var settings = new AudioOutputSettings();

        Assert.Equal(AudioOutputSettings.FollowDevice, settings.OutputRate);
        Assert.True(settings.FollowsDevice);
        Assert.False(settings.DrivesDeviceRate);
        Assert.Equal(48000, settings.PinnedOutputRate(48000));
    }

    [Fact]
    public void FollowingTheDevice_WithNoDeviceToAsk_PinsNothing()
    {
        // A platform that cannot report the device's rate has nothing to follow. Leaving the output
        // unpinned is no worse than that platform could manage anyway.
        var settings = new AudioOutputSettings { OutputRate = AudioOutputSettings.FollowDevice };

        Assert.Equal(0, settings.PinnedOutputRate(0));
        Assert.Equal(44100, settings.ResolveOutputFormat(44100).SampleRate);
    }

    [Fact]
    public void BitPerfect_PinsNothingButDrivesTheDevice()
    {
        // Not a rate: the bus carries each file's own, and the hardware is asked to follow it there. So
        // there is nothing to pin, and every track is a reason to move the device.
        var settings = new AudioOutputSettings { OutputRate = AudioOutputSettings.BitPerfect };

        Assert.Equal(0, settings.PinnedOutputRate(48000));
        Assert.True(settings.IsBitPerfect);
        Assert.True(settings.DrivesDeviceRate);
        Assert.Equal(96000, settings.ResolveOutputFormat(96000, 48000).SampleRate);
    }

    [Fact]
    public void BitPerfect_TakesTheStoredValueOfTheSettingItReplaced()
    {
        // "Switch device rate per track" was -1, and somebody who chose it wanted their files to reach the
        // hardware unresampled. Bit-perfect is that with the rest of the promise kept, so the stored value
        // carries over rather than being migrated to something they did not choose.
        Assert.Equal(-1, AudioOutputSettings.BitPerfect);
    }

    [Fact]
    public void ExclusiveControl_IsOffUntilAskedFor_AndTravelsWithTheRate()
    {
        // Both halves arrive on one event and are applied together: a mode applied without the bargain it
        // was chosen with would hold the device when the user said shared, or let it go when they did not.
        var settings = new AudioOutputSettings();
        Assert.False(settings.TakesExclusiveControl);

        settings.Apply(AudioOutputSettings.BitPerfect, takesExclusiveControl: true);

        Assert.True(settings.IsBitPerfect);
        Assert.True(settings.TakesExclusiveControl);
    }

    [Fact]
    public void AChosenRate_WinsOverWhateverTheDeviceIsOn()
    {
        // Choosing a rate is asking the hardware to run at it, so the device's current rate is not
        // consulted — it is the thing being changed.
        var settings = new AudioOutputSettings { OutputRate = 96000 };

        Assert.Equal(96000, settings.PinnedOutputRate(48000));
        Assert.True(settings.DrivesDeviceRate);
        Assert.Equal(96000, settings.ResolveOutputFormat(44100, 48000).SampleRate);
    }

    [Fact]
    public void SelectableRates_AreTheDevicesOwnWhereItCanListThem()
    {
        Assert.Equal(DeviceRates, AudioOutputSettings.SelectableRates(DeviceRates));
    }

    [Fact]
    public void SelectableRates_FallBackToTheCommonHardwareRates()
    {
        // Windows and Linux cannot enumerate today, and an empty picker would be worse than a standard one.
        var offered = AudioOutputSettings.SelectableRates([]);

        Assert.Equal(AudioOutputSettings.StandardSampleRates, offered);
        Assert.Contains(44100, offered);
        Assert.Contains(192000, offered);
    }

    [Fact]
    public void NoRateOffered_IsOneNoSoundCardRunsAt()
    {
        // The list describes the hardware now, so the deliberately-degraded rates that used to sit in it as
        // a resampling effect are gone — a device would only refuse them.
        Assert.DoesNotContain(8000, AudioOutputSettings.StandardSampleRates);
        Assert.DoesNotContain(22050, AudioOutputSettings.StandardSampleRates);
    }

    [Fact]
    public void StartupOutputFormat_IsTheDevicesRateBeforeAnythingPlays()
    {
        // Nothing is playing, so the only thing to go on is the hardware.
        Assert.Equal(48000, new AudioOutputSettings().StartupOutputFormat(48000).SampleRate);
        Assert.Equal(PcmFormat.DefaultBus, new AudioOutputSettings().StartupOutputFormat());
    }
}
