// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.OsIntegration;
using Aurena.Testing;

namespace Aurena.Tests.OsIntegration;

// One event, one question: hold the machine awake exactly while something is playing, and only while the user
// asked for it. The hold and the release are each taken once, because both platform APIs are reference-counted
// and a double release is how a laptop ends up never sleeping again.
public sealed class SleepInhibitCoordinatorTests
{
    private readonly SyncBus _bus = new();
    private readonly FakeSleepInhibitor _inhibitor = new();

    private SleepInhibitCoordinator Create(bool preventSleep = true)
        => new(_bus, _inhibitor, new OsIntegrationSettings { PreventSleep = preventSleep });

    private void State(PlayerState state) => _bus.PublishSync(new MediaPlayerStateChangedEvent(state));

    [Fact]
    public void Playing_HoldsTheMachineAwake()
    {
        _ = Create();

        State(PlayerState.Playing);

        Assert.Equal(1, _inhibitor.Acquires);
    }

    [Fact]
    public void Paused_LetsItSleepAgain()
    {
        _ = Create();
        State(PlayerState.Playing);

        // A pause left on overnight is exactly the case where the machine should be allowed to suspend.
        State(PlayerState.Paused);

        Assert.Equal(1, _inhibitor.Releases);
    }

    [Fact]
    public void Stopped_LetsItSleepAgain()
    {
        _ = Create();
        State(PlayerState.Playing);

        State(PlayerState.NoMedia);

        Assert.Equal(1, _inhibitor.Releases);
    }

    [Fact]
    public void StayingPlaying_HoldsItOnlyOnce()
    {
        _ = Create();

        State(PlayerState.Playing);
        State(PlayerState.Playing);
        State(PlayerState.Playing);

        Assert.Equal(1, _inhibitor.Acquires);
    }

    [Fact]
    public void OffByDefault_NeverHoldsIt()
    {
        _ = Create(preventSleep: false);

        State(PlayerState.Playing);

        Assert.Equal(0, _inhibitor.Acquires);
    }

    [Fact]
    public void TurningItOnMidAlbum_TakesTheHoldWithoutWaitingForTheNextTrack()
    {
        _ = Create(preventSleep: false);
        State(PlayerState.Playing);

        _bus.Publish(new OsIntegrationSettingsChangedEvent(false, false, true));

        Assert.Equal(1, _inhibitor.Acquires);
    }

    [Fact]
    public void TurningItOffMidAlbum_LetsItSleepStraightAway()
    {
        _ = Create();
        State(PlayerState.Playing);

        _bus.Publish(new OsIntegrationSettingsChangedEvent(false, false, false));

        Assert.Equal(1, _inhibitor.Releases);
    }

    [Fact]
    public void PlatformThatCannotHoldIt_IsNeverAskedTo()
    {
        _inhibitor.IsSupported = false;

        _ = Create();
        State(PlayerState.Playing);

        Assert.Equal(0, _inhibitor.Acquires);
    }

    [Fact]
    public void ShutDown_LetsItSleepAndStopsListening()
    {
        var coordinator = Create();
        State(PlayerState.Playing);

        coordinator.ShutDown();

        Assert.Equal(1, _inhibitor.Releases);

        State(PlayerState.Playing);
        Assert.Equal(1, _inhibitor.Acquires);
    }
}
