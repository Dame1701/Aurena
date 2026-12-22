// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// The "Up Next" panel's edit gestures. Commands: published from the UI thread and applied on the audio
// service's serial lane, which owns the queue state — so the panel never mutates that state directly
// (AURBUS002). The resulting queue is announced back as a PlayQueueChangedEvent notification.

/// <summary>Removes one queued entry (by its stable id) from the "Up Next" queue.</summary>
public sealed record RemoveFromPlayQueueRequestedEvent(Guid EntryId) : AppEvent, IIntegrationEvent, IAppCommand;

/// <summary>
///     Moves one queued entry beside another — the "Up Next" panel's drag gesture. Both ends are named by
///     their stable ids, never by position: the panel works from a snapshot, and the head can drain while a
///     row is in flight, so an index would apply the move to whatever had shifted into that slot.
/// </summary>
public sealed record ReorderPlayQueueRequestedEvent(Guid EntryId, Guid TargetEntryId, bool InsertBefore)
    : AppEvent, IIntegrationEvent, IAppCommand;

/// <summary>Empties the "Up Next" queue; the active collection then resumes where it would have been.</summary>
public sealed record ClearPlayQueueRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;