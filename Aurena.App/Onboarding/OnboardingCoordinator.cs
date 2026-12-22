// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Configuration;

namespace Aurena.Onboarding;

// The first-run trigger. The shell calls EvaluateAsync once the main window is shown (so the folder picker
// the tour needs has a top-level window, and the pool cache is primed); this decides whether to offer the
// onboarding tour and, if so, publishes StartOnboardingRequestedEvent for the overlay to pick up. The gate
// is deliberately conservative — it fires only on a genuine first run — so the tour never appears at random.
internal sealed class OnboardingCoordinator
{
    private readonly IConfiguration _configuration;
    private readonly AppEnvironment _environment;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly OnboardingSettings _settings;

    // Fire-once guard: window-shown/activation can be raised more than once, but the offer is evaluated a
    // single time per process either way.
    private bool _evaluated;

    public OnboardingCoordinator(
        IMemoryMessageBus messageBus,
        IMediaPoolService mediaPoolService,
        OnboardingSettings settings,
        AppEnvironment environment,
        IConfiguration configuration)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _settings = settings;
        _environment = environment;
        _configuration = configuration;
    }

    // Offers the tour iff ALL hold: onboarding not already complete; no media pool exists yet; not the Pi
    // kiosk (it seeds a pool from config, no picker); not a test-mode launch; and not disabled by deployment
    // config. Any miss is a silent no-op. Evaluated once — later calls return immediately.
    public async Task EvaluateAsync()
    {
        if (_evaluated)
        {
            return;
        }

        _evaluated = true;

        if (_settings.Completed
            || _environment.IsKiosk
            || _environment.IsTestMode
            || _configuration.GetValue<bool>("Onboarding:Disabled"))
        {
            return;
        }

        var pools = await _mediaPoolService.GetAllAsync();
        if (pools.Count > 0)
        {
            return;
        }

        _messageBus.Publish(new StartOnboardingRequestedEvent());
    }
}