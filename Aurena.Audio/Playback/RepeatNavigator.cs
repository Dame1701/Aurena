// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The Repeat play mode: the neighbour in either direction is the current track again, so the engine loops
// it through the normal transition path (a crossfade when enabled, otherwise a gapless instant swap) rather
// than stopping at end-of-stream. Stateless.
internal sealed class RepeatNavigator : ITrackNavigator
{
    public NextTrackSelection? PeekNext(PlaybackCursor cursor) => Current(cursor);

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor) => Current(cursor);

    // Previous replays the current track, so it's available whenever a track is loaded.
    public bool HasPrevious(PlaybackCursor cursor) => cursor.OrderedTracks.Count > 0;

    public void OnAdvanced(PlaybackCursor cursor)
    {
    }

    public void OnMovedBack(PlaybackCursor cursor)
    {
    }

    public void OnCollectionChanged(PlaybackCursor cursor)
    {
    }

    private static NextTrackSelection? Current(PlaybackCursor cursor)
    {
        if ((uint)cursor.CurrentIndex >= (uint)cursor.OrderedTracks.Count)
        {
            return null;
        }

        return new NextTrackSelection(cursor.OrderedTracks[cursor.CurrentIndex], cursor.CurrentIndex);
    }
}