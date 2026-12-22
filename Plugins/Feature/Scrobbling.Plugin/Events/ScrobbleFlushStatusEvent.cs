// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Scrobbling.Plugin.Events;

// Published by the flush service after each pass so the settings panel can show the outbox depth and last
// success — the difference between a queue the user trusts and one they only hope is working. Domain event:
// published and consumed within this plugin.
internal sealed record ScrobbleFlushStatusEvent(int Pending, DateTime? LastSuccessUtc)
    : AppEvent, IDomainEvent;