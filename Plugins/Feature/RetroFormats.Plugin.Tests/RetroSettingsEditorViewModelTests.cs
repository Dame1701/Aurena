// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    // The section auto-saves: editing any field persists it, with no Apply button.
    [Fact]
    public void EditingAField_PersistsImmediately()
    {
        var settings = new RetroFormatsSettings();
        var vm = CreateViewModel(settings);

        vm.StereoSeparation = 42;

        Assert.Equal(42, _bus.Published.OfType<RetroSettingsChangedEvent>().Last().StereoSeparation);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new RetroFormatsSettings
        {
            StereoSeparation = 30
        });

        Assert.Empty(_bus.Published);
    }

    // The live HVSC-path sync is a reflection of a change already persisted by whoever published it (the
    // scan), so applying it must not echo a fresh save back onto the bus.
    [Fact]
    public void ReceivingTheLiveHvscPath_DoesNotEchoASave()
    {
        var settings = new RetroFormatsSettings();
        var vm = CreateViewModel(settings);

        settings.HvscPath = "/music/C64Music";
        _bus.Publish(RetroSettingsChangedEvent.From(settings));

        // The only event on the bus is the one this test published; the VM added none of its own.
        Assert.Single(_bus.Published.OfType<RetroSettingsChangedEvent>());
    }
}