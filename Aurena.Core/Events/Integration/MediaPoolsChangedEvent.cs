// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// Raised whenever the set of media pools changes (added, updated, deleted, or the
// default reassigned). Lets UI that gates on pool availability re-evaluate live.
public sealed record MediaPoolsChangedEvent : AppEvent, IIntegrationEvent;