// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Testing;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// The Retro settings editor snapshots the settings into its bound properties at construction. The HVSC
// path, though, can be filled in from outside the editor — the library scan auto-detects it and publishes
// RetroSettingsChangedEvent — so the editor subscribes and reflects that field live (marshalled inline
// here by ImmediateDispatcher). Without this, the found path only showed after an app restart.
public sealed class RetroSettingsEditorViewModelTests
{
    private readonly SyncBus _bus = new();

    private RetroSettingsEditorViewModel CreateViewModel(RetroFormatsSettings settings)
        => new(_bus, settings, new ImmediateDispatcher());

    [Fact]
    public void SettingsChangedEvent_UpdatesTheHvscPathLive()
    {
        var settings = new RetroFormatsSettings();
        var vm = CreateViewModel(settings);
        Assert.Equal(string.Empty, vm.HvscPath);

        // Mirror the scan's auto-detect: the singleton is updated and the change is announced on the bus.
        settings.HvscPath = "/music/C64Music";
        _bus.Publish(RetroSettingsChangedEvent.From(settings));

        Assert.Equal("/music/C64Music", vm.HvscPath);
    }

    // Only HvscPath tracks the event — the other fields are the user's to edit, so an event arriving while
    // they have unsaved changes must not overwrite them.
    [Fact]
    public void SettingsChangedEvent_DoesNotClobberOtherUnsavedFields()
    {
        var settings = new RetroFormatsSettings();
        var vm = CreateViewModel(settings);
        vm.StereoSeparation = 42;

        settings.HvscPath = "/music/C64Music";
        _bus.Publish(RetroSettingsChangedEvent.From(settings));

        Assert.Equal("/music/C64Music", vm.HvscPath);
        Assert.Equal(42, vm.StereoSeparation);
    }
}
