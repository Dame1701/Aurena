using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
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
    private readonly JsonEqualizerPresetCatalog _catalog = new();

    private AudioProcessingEditorViewModel CreateViewModel(EqualizerSettings? settings = null)
    {
        return new AudioProcessingEditorViewModel(
            _bus, new CrossfadeSettings(), new VuMeterSettings(),
            settings ?? new EqualizerSettings(), _catalog,
            new VuMeterViewModel(_bus, new ImmediateDispatcher(), new VuMeterSettings()),
            new ImmediateDispatcher());
    }

    [Fact]
    public void SelectingPreset_PublishesItsCurve_MovesSliders_AndPersistsAsManual()
    {
        // Arrange
        var vm = CreateViewModel();
        var rock = _catalog.Find("Rock")!;

        // Act
        vm.SelectedPresetName = "Rock";

        // Assert — the curve is published with the preset name as its label...
        var gainsEvent = _bus.Published.OfType<EqualizerGainsChangedEvent>().Last();
        Assert.Equal("Rock", gainsEvent.SourceLabel);
        Assert.Equal(rock.Gains, gainsEvent.Gains);

        // ...the sliders mirror it...
        Assert.Equal(rock.Gains, vm.Bands.Select(b => b.Gain).ToArray());

        // ...and the persisted state is Manual + the selected preset.
        var settingsEvent = _bus.Published.OfType<EqualizerSettingsChangedEvent>().Last();
        Assert.Equal(EqualizerMode.Manual, settingsEvent.Mode);
        Assert.Equal("Rock", settingsEvent.SelectedPresetName);
        Assert.Equal(rock.Gains, settingsEvent.ManualGains);
    }

    [Fact]
    public void DraggingABand_ClearsTheSelectedPreset_AndAppliesLive()
    {
        // Arrange — start from a preset.
        var vm = CreateViewModel();
        vm.SelectedPresetName = "Rock";

        // Act — simulate the user dragging band 0.
        vm.Bands[0].Gain = 9;

        // Assert — selection clears (custom curve) and the live per-band event fired.
        Assert.Null(vm.SelectedPresetName);
        var bandEvent = _bus.Published.OfType<EqualizerBandChangedEvent>().Last();
        Assert.Equal(0, bandEvent.BandIndex);
        Assert.Equal(9, bandEvent.Gain);
    }

    [Fact]
    public void Construction_SeedsSlidersFromSavedManualGains()
    {
        // Arrange
        var saved = new EqualizerSettings { ManualGains = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10] };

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
        _bus.Publish(new EqualizerGainsChangedEvent([3, 3, 3, 3, 3, 3, 3, 3, 3, 3], "Auto: Rock"));

        // Assert — sliders mirror the applied gains.
        Assert.All(vm.Bands, b => Assert.Equal(3, b.Gain));
    }

    [Fact]
    public void SwitchingMode_PersistsTheNewMode()
    {
        // Arrange
        var vm = CreateViewModel();

        // Act
        vm.Mode = EqualizerMode.Auto;

        // Assert
        var settingsEvent = _bus.Published.OfType<EqualizerSettingsChangedEvent>().Last();
        Assert.Equal(EqualizerMode.Auto, settingsEvent.Mode);
        Assert.True(vm.IsAuto);
        Assert.False(vm.IsManual);
    }

    [Fact]
    public void DraggingABand_WhileInAuto_DropsToManual()
    {
        // Arrange
        var vm = CreateViewModel(new EqualizerSettings { Mode = EqualizerMode.Auto });

        // Act — the user grabs a slider.
        vm.Bands[2].Gain = 6;

        // Assert — per the plan, a manual edit drops auto-mode.
        Assert.Equal(EqualizerMode.Manual, vm.Mode);
    }

    [Fact]
    public void Bypassing_FlattensTheEngine_AndDisablesEditing()
    {
        // Arrange — a manual curve is loaded.
        var vm = CreateViewModel(new EqualizerSettings
            { Mode = EqualizerMode.Manual, ManualGains = [3, 3, 3, 3, 3, 3, 3, 3, 3, 3] });

        // Act
        vm.IsBypassed = true;

        // Assert — a flat curve is published, the mode buttons read unchecked, and editing is disabled.
        var gainsEvent = _bus.Published.OfType<EqualizerGainsChangedEvent>().Last();
        Assert.All(gainsEvent.Gains, g => Assert.Equal(0, g));
        Assert.False(vm.IsManual);
        Assert.False(vm.IsAuto);
        Assert.False(vm.CanEditEqualizer);

        // ...and the bypass flag is persisted while the saved mode/curve are untouched.
        var settingsEvent = _bus.Published.OfType<EqualizerSettingsChangedEvent>().Last();
        Assert.True(settingsEvent.Bypassed);
        Assert.Equal(EqualizerMode.Manual, settingsEvent.Mode);
    }

    [Fact]
    public void Unbypassing_RestoresThePreviousMode_AndReappliesManualCurve()
    {
        // Arrange — bypassed, but the saved mode is Manual with a curve.
        var vm = CreateViewModel(new EqualizerSettings
        {
            Bypassed = true, Mode = EqualizerMode.Manual, ManualGains = [3, 3, 3, 3, 3, 3, 3, 3, 3, 3]
        });
        Assert.False(vm.IsManual);

        // Act
        vm.IsBypassed = false;

        // Assert — Manual reactivates, editing re-enables, and the saved curve is re-applied.
        Assert.True(vm.IsManual);
        Assert.True(vm.CanEditEqualizer);
        var gainsEvent = _bus.Published.OfType<EqualizerGainsChangedEvent>().Last();
        Assert.Equal(new[] { 3d, 3, 3, 3, 3, 3, 3, 3, 3, 3 }, gainsEvent.Gains);
    }

    [Fact]
    public void Bypass_PreservesTheAutoModeChoice()
    {
        // Arrange — Auto mode.
        var vm = CreateViewModel(new EqualizerSettings { Mode = EqualizerMode.Auto });

        // Act — bypass, then un-bypass.
        vm.IsBypassed = true;
        vm.IsBypassed = false;

        // Assert — the Auto choice survived the round-trip.
        Assert.True(vm.IsAuto);
        Assert.Equal(EqualizerMode.Auto, vm.Mode);
    }

    [Fact]
    public void ChangingStrategy_PersistsIt()
    {
        // Arrange
        var vm = CreateViewModel(new EqualizerSettings { Mode = EqualizerMode.Auto });

        // Act
        vm.AutoStrategy = GenreBlendStrategy.BlendAll;

        // Assert
        var settingsEvent = _bus.Published.OfType<EqualizerSettingsChangedEvent>().Last();
        Assert.Equal(GenreBlendStrategy.BlendAll, settingsEvent.AutoStrategy);
    }
}