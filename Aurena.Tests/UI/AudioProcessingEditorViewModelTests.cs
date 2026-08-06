// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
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

    private AudioProcessingEditorViewModel CreateViewModel(EqualiserSettings? settings = null)
        => new(
            _bus, new CrossfadeSettings(), new VuMeterSettings(),
            settings ?? new EqualiserSettings(), new LoudnessSettings(), _catalog,
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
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

        // Assert — no events fired during seeding, and the sliders reflect the saved curve.
        Assert.Equal(saved.ManualGains, vm.Bands.Select(b => b.Gain).ToArray());
        Assert.Empty(_bus.Published);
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
}