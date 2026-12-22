// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Scrobbling.Plugin.Events;

// Published by the settings panel when it opens to ask the flush service for the current outbox depth and
// last-scrobbled time, so the status line is populated immediately rather than only after the next poll.
// The flush service answers with a ScrobbleFlushStatusEvent. Domain event.
internal sealed record ScrobbleStatusRequestedEvent : AppEvent, IDomainEvent;