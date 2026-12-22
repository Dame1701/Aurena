// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;
using Aurena.OsIntegration;
using Aurena.UI.Editors;

namespace Aurena.Tests.OsIntegration;

// Three switches that auto-save, sorted into the new OS Integration category. The one rule with teeth is that the
// media-keys switch cannot be touched while the now-playing surface is off — every platform routes those keys
// to whoever owns that surface, so there would be nothing to claim — while the stored preference behind it is
// left alone, so turning the surface back on restores the choice the user last made.
public sealed class OsIntegrationSettingsViewModelTests
{
    private readonly FakeNowPlayingBridge _bridge = new();
    private readonly SyncBus _bus = new();
    private readonly FakeSleepInhibitor _inhibitor = new();

    private OsIntegrationSettingsViewModel Create(OsIntegrationSettings? settings = null)
        => new(_bus, settings ?? new OsIntegrationSettings(), _bridge, _inhibitor);

    private OsIntegrationSettingsChangedEvent LastPublished()
        => _bus.Published.OfType<OsIntegrationSettingsChangedEvent>().Last();

    [Fact]
    public void ItSortsIntoTheOsIntegrationCategory()
        => Assert.Equal(SettingsSectionCategory.OsIntegration, Create().Category);

    [Fact]
    public void TheEditorOpensOnTheStoredValues()
    {
        var vm = Create(new OsIntegrationSettings
        {
            ShowNowPlaying = true,
            RespondToMediaKeys = true,
            PreventSleep = true
        });

        Assert.True(vm.ShowNowPlaying);
        Assert.True(vm.RespondToMediaKeys);
        Assert.True(vm.PreventSleep);
    }

    [Fact]
    public void EverythingIsOffToStartWith()
    {
        var vm = Create();

        // Each switch takes something belonging to the whole machine, and the macOS back-end behind the first
        // two has yet to run on a second Mac. They flip to on once that is verified.
        Assert.False(vm.ShowNowPlaying);
        Assert.False(vm.RespondToMediaKeys);
        Assert.False(vm.PreventSleep);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = Create(new OsIntegrationSettings
        {
            ShowNowPlaying = true
        });

        Assert.Empty(_bus.Published);
    }

    [Fact]
    public void EachSwitch_PersistsAllThreeOnChange()
    {
        var vm = Create();

        vm.ShowNowPlaying = true;
        Assert.Equal(new OsIntegrationSettingsChangedEvent(true, false, false), LastPublished());

        vm.RespondToMediaKeys = true;
        Assert.Equal(new OsIntegrationSettingsChangedEvent(true, true, false), LastPublished());

        vm.PreventSleep = true;
        Assert.Equal(new OsIntegrationSettingsChangedEvent(true, true, true), LastPublished());
    }

    [Fact]
    public void SettingASwitchToWhatItAlreadyIs_DoesNotPersist()
    {
        var vm = Create();

        vm.PreventSleep = false;

        Assert.Empty(_bus.Published);
    }

    [Fact]
    public void TheMediaKeysSwitch_IsDeadWhileTheSurfaceIsOff()
    {
        var vm = Create();

        Assert.False(vm.CanRespondToMediaKeys);

        vm.ShowNowPlaying = true;
        Assert.True(vm.CanRespondToMediaKeys);

        vm.ShowNowPlaying = false;
        Assert.False(vm.CanRespondToMediaKeys);
    }

    [Fact]
    public void TurningTheSurfaceOff_KeepsTheMediaKeysPreference()
    {
        var vm = Create(new OsIntegrationSettings
        {
            ShowNowPlaying = true,
            RespondToMediaKeys = true
        });

        vm.ShowNowPlaying = false;

        // Remembered rather than reset, so turning the surface back on restores the user's own choice.
        Assert.True(vm.RespondToMediaKeys);
    }

    [Fact]
    public void APlatformThatOffersSomething_ShowsNoNote()
    {
        var vm = Create();

        Assert.True(vm.IsSupportedHere);
        Assert.Empty(vm.SupportedNote);
    }

    [Fact]
    public void APlatformThatOffersNothing_SaysSoRatherThanGoingQuiet()
    {
        _bridge.Capabilities = NowPlayingCapabilities.None;
        _inhibitor.IsSupported = false;

        var vm = Create();

        Assert.False(vm.IsSupportedHere);
        Assert.NotEmpty(vm.SupportedNote);
    }

    [Fact]
    public void ASleepHoldAlone_CountsAsSomethingToOffer()
    {
        _bridge.Capabilities = NowPlayingCapabilities.None;
        _inhibitor.IsSupported = true;

        Assert.True(Create().IsSupportedHere);
    }
}
