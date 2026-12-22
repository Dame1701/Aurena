// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Asks the Scan hub to begin a full library scan immediately (used by the library empty-state
///     "scan now" prompts, which also navigate to the Scan tab). A command — the Scan hub is its one
///     intended owner.
/// </summary>
public sealed record StartMediaScanRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;