// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The Normal play mode: sequential with wrap-around. Stateless — the neighbour is a pure function of the
// cursor, so nothing is carried and the commit callbacks are no-ops.
internal sealed class LinearNavigator : ITrackNavigator
{
    public NextTrackSelection? PeekNext(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        if (count == 0)
        {
            return null;
        }

        var next = cursor.CurrentIndex >= count - 1 ? 0 : cursor.CurrentIndex + 1;
        return new NextTrackSelection(cursor.OrderedTracks[next], next);
    }

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        if (count == 0)
        {
            return null;
        }

        var prev = cursor.CurrentIndex <= 0 ? count - 1 : cursor.CurrentIndex - 1;
        return new NextTrackSelection(cursor.OrderedTracks[prev], prev);
    }

    // Previous always wraps, so it's available whenever there's a track to wrap around.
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
}
