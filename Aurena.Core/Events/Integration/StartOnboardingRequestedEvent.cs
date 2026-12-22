// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Asks the first-run onboarding overlay to begin the tour. Published once, by
///     <c>OnboardingCoordinator</c>, only when the launch state warrants it (a genuine first run with no
///     media pools). A command — the onboarding overlay is its one intended owner.
/// </summary>
public sealed record StartOnboardingRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;