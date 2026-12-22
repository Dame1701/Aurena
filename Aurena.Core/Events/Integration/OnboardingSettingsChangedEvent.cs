// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// Broadcast when onboarding completion changes. Concrete cross-assembly subscribers — the host's
// OnboardingCompletionCoordinator (updates the live singleton the first-run trigger reads) and
// SettingsPersistenceService (saves it into appsettings.json) — so it is an integration event, a
// notification carrying the single flag.
public sealed record OnboardingSettingsChangedEvent(bool Completed) : AppEvent, IIntegrationEvent;