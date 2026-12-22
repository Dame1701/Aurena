// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Onboarding;
using NSubstitute;

namespace Aurena.Tests.UI;

// The first-run wizard shows only while OnboardingSettings.Completed is false. This coordinator flips that
// flag the first time a media pool exists (whatever created it) and never flips it back, so the wizard can
// never reappear once the user has a library. These tests pin: the flip + persistence publish on the first
// pool, idempotence on later changes, the no-op while there are still zero pools, and the mirror of the
// persisted flag into the live singleton.
public sealed class OnboardingCompletionCoordinatorTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPoolService = Substitute.For<IMediaPoolService>();
    private readonly OnboardingSettings _settings = new();

    private OnboardingCompletionCoordinator Create()
        => new(_bus, _mediaPoolService, _settings);

    private void HavePools(params MediaPool[] pools)
        => _mediaPoolService.GetAllAsync().Returns(pools);

    private static MediaPool APool()
        => new()
        {
            Name = "Music",
            RootPath = "/music",
            IsDefault = true
        };

    [Fact]
    public void FirstPoolAppearing_SetsCompletedAndPublishesOnce()
    {
        HavePools(APool());
        Create();

        _bus.Publish(new MediaPoolsChangedEvent());

        Assert.True(_settings.Completed);
        Assert.Single(_bus.Published.OfType<OnboardingSettingsChangedEvent>(), e => e.Completed);
    }

    [Fact]
    public void PoolChange_WhenNoPoolsExist_DoesNothing()
    {
        HavePools();
        Create();

        _bus.Publish(new MediaPoolsChangedEvent());

        Assert.False(_settings.Completed);
        Assert.Empty(_bus.Published.OfType<OnboardingSettingsChangedEvent>());
    }

    [Fact]
    public void AlreadyCompleted_LaterPoolChange_DoesNotRepublish()
    {
        _settings.Completed = true;
        HavePools(APool());
        Create();

        _bus.Publish(new MediaPoolsChangedEvent());

        Assert.Empty(_bus.Published.OfType<OnboardingSettingsChangedEvent>());
    }

    [Fact]
    public void SecondPoolChange_AfterFirstFlip_DoesNotRepublish()
    {
        HavePools(APool());
        Create();

        _bus.Publish(new MediaPoolsChangedEvent());
        _bus.Publish(new MediaPoolsChangedEvent());

        Assert.Single(_bus.Published.OfType<OnboardingSettingsChangedEvent>());
    }

    [Fact]
    public void SettingsChangedEvent_IsMirroredIntoLiveSingleton()
    {
        Create();

        _bus.Publish(new OnboardingSettingsChangedEvent(true));

        Assert.True(_settings.Completed);
    }
}