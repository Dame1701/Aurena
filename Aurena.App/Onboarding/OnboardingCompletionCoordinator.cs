// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;

namespace Aurena.Onboarding;

// Sets the one-shot OnboardingSettings.Completed flag the first time a media pool exists, so the first-run
// wizard — which shows only when there are zero pools and onboarding is not yet complete — never reappears
// once the user has a library, whether they added the pool through the wizard, the Media Pools editor, or
// any other route. Owns the live singleton and applies each change on its own bus lane (the trigger only
// ever reads it). Mirrors BackupSettingsCoordinator.
internal sealed class OnboardingCompletionCoordinator
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly OnboardingSettings _settings;

    public OnboardingCompletionCoordinator(
        IMemoryMessageBus messageBus, IMediaPoolService mediaPoolService, OnboardingSettings settings)
    {
        _messageBus = messageBus;
        _mediaPoolService = mediaPoolService;
        _settings = settings;

        // Mirror the flag into the live singleton (the persistence path publishes it too), and flip it the
        // first time pools appear. Both handlers run on this coordinator's serial lane, so the read below
        // never races the write above.
        messageBus.Subscribe<OnboardingSettingsChangedEvent>(OnSettingsChanged);
        messageBus.SubscribeAsync<MediaPoolsChangedEvent>(OnMediaPoolsChanged);
    }

    private void OnSettingsChanged(OnboardingSettingsChangedEvent e)
    {
        _settings.Completed = e.Completed;
    }

    private async Task OnMediaPoolsChanged(MediaPoolsChangedEvent e)
    {
        // Already onboarded — nothing to do, and never flip back (a later "all pools deleted" must not
        // resurrect the wizard).
        if (_settings.Completed)
        {
            return;
        }

        var pools = await _mediaPoolService.GetAllAsync();
        if (pools.Count == 0)
        {
            return;
        }

        // Publish rather than set directly: the settings-changed subscriber above applies it to the live
        // singleton and SettingsPersistenceService writes it through to appsettings.json in one path.
        _messageBus.Publish(new OnboardingSettingsChangedEvent(true));
    }
}