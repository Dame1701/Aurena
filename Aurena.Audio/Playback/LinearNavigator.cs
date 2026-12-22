// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The Normal play mode: sequential with wrap-around. Stateless — the neighbour is a pure function of the
// cursor, so nothing is carried and the commit callbacks are no-ops.
internal sealed class LinearNavigator : ITrackNavigator
{
    // When true (LoopMode.All) the ends wrap: past the last track loops to the first, before the first to the
    // last. When false (LoopMode.Off) the ends are hard stops — a peek past them returns null so the engine's
    // next slot empties and playback stops at end-of-collection. Set by the audio service when the loop mode
    // changes; defaults to wrapping so a bare navigator behaves as the historical Normal mode did.
    public bool Loop { get; set; } = true;

    public NextTrackSelection? PeekNext(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        if (count == 0)
        {
            return null;
        }

        if (cursor.CurrentIndex >= count - 1)
        {
            // End of the collection: loop wraps to the first track, otherwise stop (empty next slot).
            return Loop ? new NextTrackSelection(cursor.OrderedTracks[0], 0) : null;
        }

        var next = cursor.CurrentIndex + 1;
        return new NextTrackSelection(cursor.OrderedTracks[next], next);
    }

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        if (count == 0)
        {
            return null;
        }

        if (cursor.CurrentIndex <= 0)
        {
            // Start of the collection: loop wraps to the last track, otherwise there is nothing behind it.
            return Loop ? new NextTrackSelection(cursor.OrderedTracks[count - 1], count - 1) : null;
        }

        var prev = cursor.CurrentIndex - 1;
        return new NextTrackSelection(cursor.OrderedTracks[prev], prev);
    }

    // With loop on, previous always wraps, so it's available whenever there's a track to wrap around; with
    // loop off there's a previous only once past the first track.
    public bool HasPrevious(PlaybackCursor cursor)
        => cursor.OrderedTracks.Count > 0 && (Loop || cursor.CurrentIndex > 0);

    public void OnAdvanced(PlaybackCursor cursor)
    {
    }

    public void OnMovedBack(PlaybackCursor cursor)
    {
    }

    public void OnCollectionChanged(PlaybackCursor cursor)
    {
    }
}