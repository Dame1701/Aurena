// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     Where an enqueued track lands in the "Up Next" queue: <see cref="Next" /> jumps it to the front (the
///     imminent next track) and <see cref="End" /> appends it after everything already queued — the two
///     "Play Next" / "Add to Queue" gestures.
/// </summary>
public enum QueuePosition
{
    /// <summary>Insert at the front of the queue so it plays immediately after the current track.</summary>
    Next,

    /// <summary>Append after everything already queued.</summary>
    End
}