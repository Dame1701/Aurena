// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     An immutable, display-ready view of one "Up Next" entry, carried to the UI so an "Up Next" panel can
///     list the queue without reaching into the live queue state. <see cref="EntryId" /> is the stable handle
///     the UI passes back to remove that exact entry (unambiguous even when the same track is queued twice).
///     Deeply immutable — ids, strings and a value-type duration — so it is safe to cross the bus and threads.
/// </summary>
public sealed record PlayQueueEntrySnapshot(
    Guid EntryId,
    string TrackName,
    string CollectionName,
    TimeSpan Duration);