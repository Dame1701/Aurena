// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.Events;
using Aurena.UI.Common;
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The Audio Processing editor owns the EQ sliders + preset dropdown. These tests drive it through a
// synchronous bus and assert the observable behaviour: picking a preset applies and persists its curve,
// the sliders mirror an applied curve, and a manual drag drops back to a custom (no-preset) state.
public sealed class AudioProcessingEditorViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly JsonEqualiserPresetCatalog _catalog = new();

    private AudioProcessingEditorViewModel CreateViewModel(
        EqualiserSettings? settings = null,
        AudioOutputSettings? outputSettings = null,
        int deviceRate = 0,
        IReadOnlyList<int>? deviceRates = null,
        AudioDeviceRateControl rateControl = AudioDeviceRateControl.SetsRateDirectly)
        => new(
            _bus, new CrossfadeSettings(), new VuMeterSettings(),
            settings ?? new EqualiserSettings(), new LoudnessSettings(),
            outputSettings ?? new AudioOutputSettings(),
            new FakeOutputDeviceRate(deviceRate, supported: deviceRates, rateControl: rateControl), _catalog,
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new SignalChainViewModel(_bus, new ImmediateDispatcher(), new AudioOutputSettings(),
                new FakeOutputDeviceRate(), new AudioProcessingAvailability(_bus, new ImmediateDispatcher(), new AudioOutputSettings())),
            new ImmediateDispatcher());

    [Fact]
    public void TickingPreset_PublishesItsCurve_MovesSliders_AndPersistsAsManual()
    {
        // Arrange
        var vm = CreateViewModel();
        var rock = _catalog.Find("Rock")!;

        // Act — tick the Rock preset.
        vm.PresetOptions.First(o => o.Name == "Rock").IsSelected = true;

        // Assert — the curve is published with the preset name as its label...
        var gainsEvent = _bus.Published.OfType<EqualiserGainsChangedEvent>().Last();
        Assert.Equal("Rock", gainsEvent.SourceLabel);
        Assert.Equal(rock.Gains, gainsEvent.Gains);

        // ...the sliders mirror it...
        Assert.Equal(rock.Gains, vm.Bands.Select(b => b.Gain).ToArray());

        // ...and the persisted state is Manual + the ticked preset.
        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.Equal(EqualiserMode.Manual, settingsEvent.Mode);
        Assert.Equal(new[]
        {
            "Rock"
        }, settingsEvent.SelectedPresetNames);
        Assert.Equal(rock.Gains, settingsEvent.ManualGains);
    }

    [Fact]
    public void TickingTwoPresets_BlendsTheirCurves_AndLabelsBoth()
    {
        // Arrange
        var vm = CreateViewModel();
        var rock = _catalog.Find("Rock")!;
        var jazz = _catalog.Find("Jazz")!;
        var blended = rock.Gains.Zip(jazz.Gains, (a, b) => (a + b) / 2).ToArray();

        // Act — tick both (catalog order is Rock then Jazz, which drives the label).
        vm.PresetOptions.First(o => o.Name == "Rock").IsSelected = true;
        vm.PresetOptions.First(o => o.Name == "Jazz").IsSelected = true;

        // Assert — the published curve is the band-by-band average, labelled with both names.
        var gainsEvent = _bus.Published.OfType<EqualiserGainsChangedEvent>().Last();
        Assert.Equal("Rock + Jazz", gainsEvent.SourceLabel);
        Assert.Equal(blended, gainsEvent.Gains);
        Assert.Equal("Rock + Jazz", vm.PresetSummary);

        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.Equal(new[]
        {
            "Rock",
            "Jazz"
        }, settingsEvent.SelectedPresetNames);
    }

    [Fact]
    public void TickingFlat_ClearsAnyOtherSelection()
    {
        // Arrange — a genre preset is already ticked.
        var vm = CreateViewModel();
        vm.PresetOptions.First(o => o.Name == "Rock").IsSelected = true;

        // Act — tick Flat.
        vm.PresetOptions.First(o => o.Name == "Flat").IsSelected = true;

        // Assert — Flat stands alone.
        Assert.Equal(new[]
        {
            "Flat"
        }, vm.PresetOptions.Where(o => o.IsSelected).Select(o => o.Name));
    }

    [Fact]
    public void TickingAGenre_WhileFlatIsSelected_ClearsFlat()
    {
        // Arrange — Flat is ticked.
        var vm = CreateViewModel();
        vm.PresetOptions.First(o => o.Name == "Flat").IsSelected = true;

        // Act — tick a genre.
        vm.PresetOptions.First(o => o.Name == "Rock").IsSelected = true;

        // Assert — Flat drops out, leaving just the genre.
        Assert.Equal(new[]
        {
            "Rock"
        }, vm.PresetOptions.Where(o => o.IsSelected).Select(o => o.Name));
    }

    [Fact]
    public void UntickingTheLastPreset_FallsBackToFlat()
    {
        // Arrange — a single genre preset is ticked.
        var vm = CreateViewModel();
        var flat = _catalog.Find("Flat")!;
        var rock = vm.PresetOptions.First(o => o.Name == "Rock");
        rock.IsSelected = true;

        // Act — untick it, leaving nothing selected.
        rock.IsSelected = false;

        // Assert — the flyout snaps to Flat rather than an untracked custom curve...
        Assert.Equal(new[]
        {
            "Flat"
        }, vm.PresetOptions.Where(o => o.IsSelected).Select(o => o.Name));
        Assert.Equal("Flat", vm.PresetSummary);

        // ...and Flat's zero curve is applied and persisted.
        var gainsEvent = _bus.Published.OfType<EqualiserGainsChangedEvent>().Last();
        Assert.Equal("Flat", gainsEvent.SourceLabel);
        Assert.Equal(flat.Gains, gainsEvent.Gains);
        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.Equal(new[]
        {
            "Flat"
        }, settingsEvent.SelectedPresetNames);
    }

    [Fact]
    public void DraggingABand_ClearsTheSelectedPresets_AndAppliesLive()
    {
        // Arrange — start from a ticked preset.
        var vm = CreateViewModel();
        vm.PresetOptions.First(o => o.Name == "Rock").IsSelected = true;

        // Act — simulate the user dragging band 0.
        vm.Bands[0].Gain = 9;

        // Assert — every preset unticks (custom curve) and the live per-band event fired.
        Assert.DoesNotContain(vm.PresetOptions, o => o.IsSelected);
        Assert.Equal("Custom", vm.PresetSummary);
        var bandEvent = _bus.Published.OfType<EqualiserBandChangedEvent>().Last();
        Assert.Equal(0, bandEvent.BandIndex);
        Assert.Equal(9, bandEvent.Gain);
    }

    [Fact]
    public void Construction_SeedsSlidersFromSavedManualGains()
    {
        // Arrange
        var saved = new EqualiserSettings
        {
            ManualGains = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]
        };

        // Act
        var vm = CreateViewModel(saved);

        // Assert — nothing fired during seeding, and the sliders reflect the saved curve. The strip the
        // editor hosts asks the output what it is doing as it is built, which is a question rather than a
        // change: everything else on the bus would be seeding mistaken for the user moving a slider.
        Assert.Equal(saved.ManualGains, vm.Bands.Select(b => b.Gain).ToArray());
        Assert.DoesNotContain(_bus.Published, e => e is not OutputAnnouncementRequestedEvent);
    }

    [Fact]
    public void AppliedGainsFromElsewhere_MoveSlidersWithoutClearingViaCallback()
    {
        // Arrange — a curve applied by something other than the dropdown (e.g. auto-mode).
        var vm = CreateViewModel();

        // Act
        _bus.Publish(new EqualiserGainsChangedEvent([3, 3, 3, 3, 3, 3, 3, 3, 3, 3], "Auto: Rock"));

        // Assert — sliders mirror the applied gains.
        Assert.All(vm.Bands, b => Assert.Equal(3, b.Gain));
    }

    [Fact]
    public void SwitchingMode_PersistsTheNewMode()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.Mode = EqualiserMode.Auto;

        // Assert
        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.Equal(EqualiserMode.Auto, settingsEvent.Mode);
        Assert.True(vm.IsAuto);
        Assert.False(vm.IsManual);
    }

    [Fact]
    public void DraggingABand_WhileInAuto_DropsToManual()
    {
        // Arrange
        var vm = CreateViewModel(new EqualiserSettings
        {
            Mode = EqualiserMode.Auto
        });

        // Act — the user grabs a slider.
        vm.Bands[2].Gain = 6;

        // Assert — per the plan, a manual edit drops auto-mode.
        Assert.Equal(EqualiserMode.Manual, vm.Mode);
    }

    [Fact]
    public void Bypassing_FlattensTheEngine_AndDisablesEditing()
    {
        // Arrange — a manual curve is loaded.
        var vm = CreateViewModel(new EqualiserSettings
        {
            Mode = EqualiserMode.Manual,
            ManualGains = [3, 3, 3, 3, 3, 3, 3, 3, 3, 3]
        });

        // Act
        vm.IsBypassed = true;

        // Assert — a flat curve is published, the mode buttons read unchecked, and editing is disabled.
        var gainsEvent = _bus.Published.OfType<EqualiserGainsChangedEvent>().Last();
        Assert.All(gainsEvent.Gains, g => Assert.Equal(0, g));
        Assert.False(vm.IsManual);
        Assert.False(vm.IsAuto);
        Assert.False(vm.CanEditEqualiser);

        // ...and the bypass flag is persisted while the saved mode/curve are untouched.
        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.True(settingsEvent.Bypassed);
        Assert.Equal(EqualiserMode.Manual, settingsEvent.Mode);
    }

    [Fact]
    public void Unbypassing_RestoresThePreviousMode_AndReappliesManualCurve()
    {
        // Arrange — bypassed, but the saved mode is Manual with a curve.
        var vm = CreateViewModel(new EqualiserSettings
        {
            Bypassed = true,
            Mode = EqualiserMode.Manual,
            ManualGains = [3, 3, 3, 3, 3, 3, 3, 3, 3, 3]
        });
        Assert.False(vm.IsManual);

        // Act
        vm.IsBypassed = false;

        // Assert — Manual reactivates, editing re-enables, and the saved curve is re-applied.
        Assert.True(vm.IsManual);
        Assert.True(vm.CanEditEqualiser);
        var gainsEvent = _bus.Published.OfType<EqualiserGainsChangedEvent>().Last();
        Assert.Equal(new[]
        {
            3d,
            3,
            3,
            3,
            3,
            3,
            3,
            3,
            3,
            3
        }, gainsEvent.Gains);
    }

    [Fact]
    public void Bypass_PreservesTheAutoModeChoice()
    {
        // Arrange — Auto mode.
        var vm = CreateViewModel(new EqualiserSettings
        {
            Mode = EqualiserMode.Auto
        });

        // Act — bypass, then un-bypass.
        vm.IsBypassed = true;
        vm.IsBypassed = false;

        // Assert — the Auto choice survived the round-trip.
        Assert.True(vm.IsAuto);
        Assert.Equal(EqualiserMode.Auto, vm.Mode);
    }

    [Fact]
    public void ChoosingAMode_WhileBypassed_LiftsBypass()
    {
        // Arrange — bypassed, with Auto as the saved mode.
        var vm = CreateViewModel(new EqualiserSettings
        {
            Bypassed = true,
            Mode = EqualiserMode.Auto
        });
        Assert.True(vm.IsBypassed);

        // Act — click Manual while bypassed; the mode buttons double as the way out of bypass.
        vm.SetModeCommand.Execute(EqualiserMode.Manual);

        // Assert — bypass lifts and Manual becomes the active mode.
        Assert.False(vm.IsBypassed);
        Assert.True(vm.IsManual);
        Assert.False(vm.IsAuto);
    }

    [Fact]
    public void ChangingStrategy_PersistsIt()
    {
        // Arrange
        var vm = CreateViewModel(new EqualiserSettings
        {
            Mode = EqualiserMode.Auto
        });

        // Act
        vm.AutoStrategy = GenreBlendStrategy.BlendAll;

        // Assert
        var settingsEvent = _bus.Published.OfType<EqualiserSettingsChangedEvent>().Last();
        Assert.Equal(GenreBlendStrategy.BlendAll, settingsEvent.AutoStrategy);
    }

    [Fact]
    public void ChangingLoudnessMode_PublishesLoudnessSettings()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.LoudnessMode = LoudnessGainMode.Track;

        // Assert
        var settingsEvent = _bus.Published.OfType<LoudnessSettingsChangedEvent>().Last();
        Assert.Equal(LoudnessGainMode.Track, settingsEvent.Mode);
        Assert.True(settingsEvent.Enabled);
    }

    [Fact]
    public void LoudnessPreAmp_IsClampedAndPublished()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act — beyond the ±15 dB range.
        vm.LoudnessPreAmpDb = 40;

        // Assert — clamped, and the published event carries the clamped value.
        Assert.Equal(15, vm.LoudnessPreAmpDb);
        Assert.Equal(15, _bus.Published.OfType<LoudnessSettingsChangedEvent>().Last().PreAmpDb);
    }

    // ── The output-rate picker ────────────────────────────────────────────────

    [Fact]
    public void ThePicker_OffersTheDefaultAndTheDevicesOwnRates()
    {
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);

        // The default is not a rate, so it is not in the device's list — but it is offered. Following each
        // file's rate is not offered here at all: that is what bit-perfect output does, and it has its own
        // control rather than sitting among the rates as one more thing to pick.
        Assert.Equal(
            [AudioOutputSettings.FollowDevice, 44100, 48000, 88200, 96000],
            vm.OutputRates);
        Assert.DoesNotContain(AudioOutputSettings.BitPerfect, vm.OutputRates);
    }

    [Fact]
    public void WhereTheDeviceCannotListItsRates_TheCommonOnesAreOffered()
    {
        // Windows and Linux: no way to enumerate what the hardware takes, but every way to put it on a rate
        // — by taking the device. Not listing is not the same as not being able to, and conflating the two
        // would hide the choice on exactly the platforms where making it costs the most.
        var vm = CreateViewModel(
            deviceRate: 48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);

        Assert.True(vm.CanDriveDeviceRate);
        Assert.True(vm.DeviceRateNeedsExclusiveAccess);
        Assert.Equal(
            [AudioOutputSettings.FollowDevice, ..AudioOutputSettings.StandardSampleRates],
            vm.OutputRates);
    }

    [Fact]
    public void TheDefault_ReportsItselfRatherThanTheRateItCurrentlyMeans()
    {
        // The picker binds two-way, so whatever the getter offers is liable to be written back through the
        // setter. Reporting the device's rate here read well and quietly turned the default — which never
        // touches the hardware — into an explicit pin that does.
        var vm = CreateViewModel(deviceRate: 88200, deviceRates: [44100, 48000, 88200, 96000]);

        Assert.Equal(AudioOutputSettings.FollowDevice, vm.OutputRate);
        Assert.False(vm.DrivesTheDeviceRate);
    }

    [Fact]
    public void WritingTheDefaultBackThroughTheSetter_DoesNotStartDrivingTheDevice()
    {
        // Exactly what the binding does on load. It must round-trip to the same state.
        var vm = CreateViewModel(deviceRate: 88200, deviceRates: [44100, 48000, 88200, 96000]);

        vm.OutputRate = vm.OutputRate;

        Assert.Equal(AudioOutputSettings.FollowDevice, vm.OutputRate);
        Assert.False(vm.DrivesTheDeviceRate);
    }

    [Fact]
    public void ChoosingARate_IsWarnedAbout_AndStaysWarnedAbout()
    {
        // The warning is about Aurena taking charge of a machine-wide setting, which stays true after the
        // device has been moved — including when the rate chosen is the one it was already on, because
        // Aurena will now hold it there against anything else that tries to change it.
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);

        vm.OutputRate = 96000;
        Assert.True(vm.DrivesTheDeviceRate);

        vm.OutputRate = 48000;
        Assert.True(vm.DrivesTheDeviceRate);
    }

    [Fact]
    public void BitPerfect_WarnsThatEachTrackMovesTheDevice()
    {
        // A different warning in kind: not one rate held, but a new one per track.
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);

        vm.BitPerfect = true;

        Assert.True(vm.DrivesTheDeviceRate);
        Assert.Contains("each track", vm.DeviceRateWarning);
    }

    [Fact]
    public void BitPerfect_AnswersTheRateQuestionAndTakesThePickerOutOfIt()
    {
        // The tick and the picker are one stored setting, so they cannot contradict each other: ticking it
        // is choosing a rate behaviour, and the picker has nothing left to ask.
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);

        vm.BitPerfect = true;

        Assert.Equal(AudioOutputSettings.BitPerfect, vm.OutputRate);
        Assert.False(vm.OutputRateSelectable);

        // And untickng returns to the default rather than to a rate the user never asked for.
        vm.BitPerfect = false;

        Assert.Equal(AudioOutputSettings.FollowDevice, vm.OutputRate);
        Assert.True(vm.OutputRateSelectable);
    }

    [Fact]
    public void BitPerfect_TakesEverythingThatChangesSamplesOutOfReach()
    {
        // The interlock the mode's promise rests on. Leaving the equaliser live while claiming nothing is
        // altered would be the one untrue thing on the page.
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);
        Assert.True(vm.AudioProcessingAvailable);

        vm.BitPerfect = true;

        Assert.False(vm.AudioProcessingAvailable);
        Assert.False(vm.CanEditEqualiser);
        Assert.Contains("bit-perfect", vm.ProcessingDisabledReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WhereARateNeedsTheDevice_ExclusiveControlIsNotAChoice()
    {
        // Windows and Linux reach a file's rate only by taking the device, so the sub-option is on and
        // fixed there — and says why rather than being a control that does nothing.
        var vm = CreateViewModel(
            deviceRate: 48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);

        vm.BitPerfect = true;

        Assert.True(vm.TakesExclusiveControl);
        Assert.False(vm.CanChooseExclusiveControl);
        Assert.Contains("No other way", vm.ExclusiveControlDescription);
    }

    [Fact]
    public void WhereTheRateIsAPropertyWrite_ExclusiveControlIsTheUsersToMake()
    {
        // macOS: the rate is a property write, so holding the device is a real decision with a real cost
        // rather than the mechanism. It starts off, because it is the invasive half.
        var vm = CreateViewModel(deviceRate: 48000, deviceRates: [44100, 48000, 88200, 96000]);

        vm.BitPerfect = true;

        Assert.True(vm.CanChooseExclusiveControl);
        Assert.False(vm.TakesExclusiveControl);

        vm.TakesExclusiveControl = true;

        Assert.True(vm.TakesExclusiveControl);
        Assert.Contains("nothing else can play through this device", vm.DeviceRateWarning);
    }

    [Fact]
    public void WhereTheDeviceCannotBeDriven_NothingIsWarnedAbout()
    {
        // A platform with neither a writable rate nor an exclusive path. Choosing a rate only changes what
        // Aurena sends — the machine is untouched, so the warning would be a lie.
        var vm = CreateViewModel(deviceRate: 48000, rateControl: AudioDeviceRateControl.None);

        vm.OutputRate = 96000;

        Assert.False(vm.DrivesTheDeviceRate);
    }

    [Fact]
    public void WhereTheRateNeedsExclusiveAccess_TheWarningSaysSo()
    {
        // "Everything on this machine follows along" and "nothing else can play through this device"
        // are different bargains, and the second is the one worth spelling out.
        var vm = CreateViewModel(
            deviceRate: 48000, rateControl: AudioDeviceRateControl.RequiresExclusiveOutput);

        vm.OutputRate = 96000;

        Assert.True(vm.DrivesTheDeviceRate);
        Assert.Contains("nothing else can play through this device", vm.DeviceRateWarning);
    }
}
