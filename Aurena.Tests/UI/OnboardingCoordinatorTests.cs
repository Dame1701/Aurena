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
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Aurena.Tests.UI;

// The first-run trigger gate: EvaluateAsync offers the tour (publishes StartOnboardingRequestedEvent) only
// on a genuine first run — onboarding not complete, zero pools, not kiosk, not test-mode, not config-
// disabled — and exactly once. These tests are the scenario matrix from the plan: the "show" case plus one
// suppressor per gate, and the fire-once guard.
public sealed class OnboardingCoordinatorTests
{
    private readonly SyncBus _bus = new();
    private readonly IMediaPoolService _mediaPoolService = Substitute.For<IMediaPoolService>();

    private OnboardingCoordinator Create(
        bool completed = false,
        bool isKiosk = false,
        bool isTestMode = false,
        bool disabled = false,
        params MediaPool[] pools)
    {
        _mediaPoolService.GetAllAsync().Returns(pools);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Onboarding:Disabled"] = disabled ? "true" : "false"
            })
            .Build();
        return new OnboardingCoordinator(
            _bus, _mediaPoolService, new OnboardingSettings
            {
                Completed = completed
            },
            new AppEnvironment(isKiosk, isTestMode), configuration);
    }

    private bool Offered()
        => _bus.Published.OfType<StartOnboardingRequestedEvent>().Any();

    private static MediaPool APool()
        => new()
        {
            Name = "Music",
            RootPath = "/music",
            IsDefault = true
        };

    [Fact]
    public async Task FreshFirstRun_OffersTheTour()
    {
        await Create().EvaluateAsync();

        Assert.True(Offered());
    }

    [Fact]
    public async Task AlreadyCompleted_DoesNotOffer()
    {
        await Create(completed: true).EvaluateAsync();

        Assert.False(Offered());
    }

    [Fact]
    public async Task PoolsExist_DoesNotOffer()
    {
        await Create(pools: APool()).EvaluateAsync();

        Assert.False(Offered());
    }

    [Fact]
    public async Task Kiosk_DoesNotOffer()
    {
        await Create(isKiosk: true).EvaluateAsync();

        Assert.False(Offered());
    }

    [Fact]
    public async Task TestMode_DoesNotOffer()
    {
        await Create(isTestMode: true).EvaluateAsync();

        Assert.False(Offered());
    }

    [Fact]
    public async Task ConfigDisabled_DoesNotOffer()
    {
        await Create(disabled: true).EvaluateAsync();

        Assert.False(Offered());
    }

    [Fact]
    public async Task EvaluatedOnce_SecondCallDoesNotReoffer()
    {
        var coordinator = Create();

        await coordinator.EvaluateAsync();
        await coordinator.EvaluateAsync();

        Assert.Single(_bus.Published.OfType<StartOnboardingRequestedEvent>());
    }

    [Fact]
    public async Task Kiosk_ShortCircuits_WithoutReadingPools()
    {
        await Create(isKiosk: true).EvaluateAsync();

        await _mediaPoolService.DidNotReceive().GetAllAsync();
    }
}