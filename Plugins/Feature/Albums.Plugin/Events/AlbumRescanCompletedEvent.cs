// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

// Fired when a rescan of an album finishes, whether or not anything changed on disk. Its whole purpose is
// to confirm even a no-op ran: the grid tile / detail header react by flashing the artwork. A notification
// (past tense), consumed only within this plugin (grid + track-list view models), so it stays a domain event.
internal sealed record AlbumRescanCompletedEvent(AlbumId Id) : AppEvent, IDomainEvent;