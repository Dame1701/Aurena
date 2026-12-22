// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Jukebox.Plugin.Jukebox;

// The Jukebox's next-track strategy, installed on the audio service as a navigator override. It ignores the
// cursor entirely — the jukebox draws "next" from its own ordered queue, not from the playing collection —
// and delegates back to the owning JukeboxService, which holds the queue and its lock. Forward-only: there
// is no "previous" in a jukebox, so PeekPrevious returns null (which also disables the transport's previous
// button via ShellMode.AllowSkipPrevious) and OnMovedBack can never be reached.
internal sealed class JukeboxNavigator(JukeboxService service) : ITrackNavigator
{
    public NextTrackSelection? PeekNext(PlaybackCursor cursor) => service.PeekNextJukeboxTrack();

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor) => null;

    public bool HasPrevious(PlaybackCursor cursor) => false;

    public void OnAdvanced(PlaybackCursor cursor) => service.OnJukeboxTrackAdvanced();

    public void OnMovedBack(PlaybackCursor cursor)
    {
    }

    public void OnCollectionChanged(PlaybackCursor cursor)
    {
    }
}