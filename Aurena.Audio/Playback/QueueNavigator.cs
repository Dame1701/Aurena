// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The "Up Next" queue as a permanent, transparent decorator over the everyday play-mode navigator. Installed
// once (not an override like the Jukebox), it sits inside ModeNavigator resolution so a Jukebox clear-override
// lands back on the queue-aware path. The inner navigator is resolved fresh on every call because the play-mode
// axes swap the underlying instance (Linear / Shuffle / Repeat) under us.
//
// Thin by design: the forward path (peek the queued head, drain it, resume the frozen context) lives in
// PlayQueueService, which owns the queue state — this just hands it the current inner navigator. Everything
// else (previous / commit-back / collection reset) delegates straight to the inner navigator: a queue is
// forward-only, so "previous" always walks the context history, exactly like every mainstream player.
internal sealed class QueueNavigator(PlayQueueService queue, Func<ITrackNavigator> inner) : ITrackNavigator
{
    public NextTrackSelection? PeekNext(PlaybackCursor cursor) => queue.PeekNext(inner(), cursor);

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor) => inner().PeekPrevious(cursor);

    public bool HasPrevious(PlaybackCursor cursor) => inner().HasPrevious(cursor);

    public void OnAdvanced(PlaybackCursor cursor) => queue.OnAdvanced(inner(), cursor);

    public void OnMovedBack(PlaybackCursor cursor) => inner().OnMovedBack(cursor);

    public void OnCollectionChanged(PlaybackCursor cursor) => inner().OnCollectionChanged(cursor);
}