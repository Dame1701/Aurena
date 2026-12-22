// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Playback;

/// <summary>
///     Durable storage for the "Up Next" queue, so it survives a relaunch. A thin load/replace contract over
///     the shared database (implemented in the infrastructure layer), mirroring how the Jukebox persists its
///     queue — the audio layer owns the queue and drives this, without depending on the data layer directly.
/// </summary>
public interface IPlayQueueStore
{
    /// <summary>The persisted entries in queue order (head first); empty when nothing was saved.</summary>
    Task<IReadOnlyList<PlayQueueEntry>> LoadAsync();

    /// <summary>Replaces the whole persisted queue with <paramref name="orderedEntries" /> in one transaction.</summary>
    Task ReplaceAsync(IReadOnlyList<PlayQueueEntry> orderedEntries);
}