// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Playback;

namespace Aurena.Tests.Playback;

// The two stateless play-mode navigators: Linear (sequential with wrap) and Repeat (loop the current track).
// Their neighbour is a pure function of the cursor, so the tests just assert the arithmetic.
public class BuiltInNavigatorTests
{
    private static IReadOnlyList<ITrack> Tracks(int count)
        => Enumerable.Range(0, count).Select(i => SharedTestData.Track(index: i, name: $"t{i}")).ToList();

    // ── Linear ───────────────────────────────────────────────────────────────

    [Fact]
    public void Linear_PeekNext_MidList_ReturnsFollowingIndex()
    {
        var tracks = Tracks(4);
        var next = new LinearNavigator().PeekNext(new PlaybackCursor(tracks, 1));

        Assert.Equal(2, next!.Value.Index);
        Assert.Same(tracks[2], next.Value.Track);
    }

    [Fact]
    public void Linear_PeekNext_AtLast_WrapsToFirst()
    {
        var tracks = Tracks(4);
        Assert.Equal(0, new LinearNavigator().PeekNext(new PlaybackCursor(tracks, 3))!.Value.Index);
    }

    [Fact]
    public void Linear_PeekPrevious_MidList_ReturnsPrecedingIndex()
    {
        var tracks = Tracks(4);
        Assert.Equal(1, new LinearNavigator().PeekPrevious(new PlaybackCursor(tracks, 2))!.Value.Index);
    }

    [Fact]
    public void Linear_PeekPrevious_AtFirst_WrapsToLast()
    {
        var tracks = Tracks(4);
        Assert.Equal(3, new LinearNavigator().PeekPrevious(new PlaybackCursor(tracks, 0))!.Value.Index);
    }

    [Fact]
    public void Linear_EmptyCollection_PeeksNull()
    {
        var nav = new LinearNavigator();
        var cursor = new PlaybackCursor([], 0);

        Assert.Null(nav.PeekNext(cursor));
        Assert.Null(nav.PeekPrevious(cursor));
    }

    [Fact]
    public void Linear_HasPrevious_WheneverThereIsATrack()
    {
        Assert.True(new LinearNavigator().HasPrevious(new PlaybackCursor(Tracks(3), 0)));
        Assert.False(new LinearNavigator().HasPrevious(new PlaybackCursor([], 0)));
    }

    // ── Linear, loop off (LoopMode.Off) ──────────────────────────────────────
    // The ends stop instead of wrapping, so end-of-collection empties the engine's next slot and playback halts.

    [Fact]
    public void Linear_LoopOff_PeekNext_AtLast_ReturnsNull()
    {
        var nav = new LinearNavigator
        {
            Loop = false
        };
        Assert.Null(nav.PeekNext(new PlaybackCursor(Tracks(4), 3)));
    }

    [Fact]
    public void Linear_LoopOff_PeekNext_MidList_StillAdvances()
    {
        var nav = new LinearNavigator
        {
            Loop = false
        };
        Assert.Equal(2, nav.PeekNext(new PlaybackCursor(Tracks(4), 1))!.Value.Index);
    }

    [Fact]
    public void Linear_LoopOff_PeekPrevious_AtFirst_ReturnsNull()
    {
        var nav = new LinearNavigator
        {
            Loop = false
        };
        Assert.Null(nav.PeekPrevious(new PlaybackCursor(Tracks(4), 0)));
    }

    [Fact]
    public void Linear_LoopOff_HasPrevious_FalseAtFirstTrack()
    {
        var nav = new LinearNavigator
        {
            Loop = false
        };
        Assert.False(nav.HasPrevious(new PlaybackCursor(Tracks(3), 0)));
        Assert.True(nav.HasPrevious(new PlaybackCursor(Tracks(3), 1)));
    }

    // ── Repeat ───────────────────────────────────────────────────────────────

    [Fact]
    public void Repeat_PeeksCurrentTrackInBothDirections()
    {
        var tracks = Tracks(4);
        var nav = new RepeatNavigator();
        var cursor = new PlaybackCursor(tracks, 2);

        Assert.Equal(2, nav.PeekNext(cursor)!.Value.Index);
        Assert.Equal(2, nav.PeekPrevious(cursor)!.Value.Index);
    }

    [Fact]
    public void Repeat_EmptyCollection_PeeksNull()
    {
        Assert.Null(new RepeatNavigator().PeekNext(new PlaybackCursor([], 0)));
    }

    [Fact]
    public void Repeat_HasPrevious_WheneverThereIsATrack()
    {
        Assert.True(new RepeatNavigator().HasPrevious(new PlaybackCursor(Tracks(3), 1)));
        Assert.False(new RepeatNavigator().HasPrevious(new PlaybackCursor([], 0)));
    }
}