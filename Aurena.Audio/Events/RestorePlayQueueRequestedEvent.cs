// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Core.Models;

namespace Aurena.Audio.Events;

// Published by the play-queue persister at startup, once it has rebuilt the saved entries into self-contained
// one-track collections. Handled by AudioPlayService on its serial lane, which repopulates the live queue —
// so the restore lands on the lane that owns the queue state rather than the persister's own thread. Domain:
// persister and handler both live in Aurena.Audio. Carries immutable snapshots, never a live aggregate.
internal sealed record RestorePlayQueueRequestedEvent(ImmutableArray<RestoredPlayQueueEntry> Entries)
    : AppEvent, IDomainEvent;

internal sealed record RestoredPlayQueueEntry(Guid EntryId, TrackCollectionSnapshot Collection, int Index);