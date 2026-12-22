// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Audio.Playback;
using Aurena.Core.Abstractions;
using Aurena.Core.Playback;

namespace Aurena.Tests.Playback;

// The stateful play-mode navigator. Models the shuffle as a materialised permutation + a carried cursor, so
// "previous" walks back the actually-heard order (D1) and forward/back moves step the position rather than
// reconstruct it. These drive the navigator the way AudioPlayService does — peek, then commit with
// OnAdvanced / OnMovedBack, moving the cursor to the committed track — with a seeded RNG for determinism.
public class ShuffleNavigatorTests
{
    private static IReadOnlyList<ITrack> Tracks(int count)
        => Enumerable.Range(0, count).Select(i => SharedTestData.Track(index: i, name: $"t{i}")).ToList();

    // Plays forward `steps` times from `start`, committing each peeked next like the audio service does, and
    // returns the indices visited in order.
    private static List<int> PlayForward(Random random, int count, int start, int steps)
    {
        var nav = new ShuffleNavigator(random);
        var cursor = new PlaybackCursor(Tracks(count), start);
        nav.OnCollectionChanged(cursor);

        var visited = new List<int>();
        for (var i = 0; i < steps; i++)
        {
            var next = nav.PeekNext(cursor);
            Assert.NotNull(next);
            cursor = cursor with
            {
                CurrentIndex = next!.Value.Index
            };
            nav.OnAdvanced(cursor);
            visited.Add(next.Value.Index);
        }

        return visited;
    }

    [Fact]
    public void PeekNext_DoesNotConsume()
    {
        var nav = new ShuffleNavigator(new Random(1));
        var cursor = new PlaybackCursor(Tracks(4), 0);
        nav.OnCollectionChanged(cursor);

        // Two peeks with no commit between them must agree — peeking never advances the cursor.
        Assert.Equal(nav.PeekNext(cursor)!.Value.Index, nav.PeekNext(cursor)!.Value.Index);
    }

    [Fact]
    public void Cycle_VisitsEveryOtherTrackExactlyOnce()
    {
        // Starting on 2 of 6, the next 5 advances should visit every other index exactly once.
        var visited = PlayForward(new Random(3), 6, 2, 5);

        Assert.Equal(Enumerable.Range(0, 6).Where(i => i != 2).OrderBy(i => i), visited.OrderBy(i => i));
    }

    [Fact]
    public void Seam_DoesNotRepeatCurrentTrackImmediately()
    {
        const int count = 4;
        var nav = new ShuffleNavigator(new Random(5));
        var cursor = new PlaybackCursor(Tracks(count), 0);
        nav.OnCollectionChanged(cursor);

        // Play a whole cycle so the next peek crosses the seam into a freshly regenerated order.
        for (var i = 0; i < count - 1; i++)
        {
            var n = nav.PeekNext(cursor)!.Value;
            cursor = cursor with
            {
                CurrentIndex = n.Index
            };
            nav.OnAdvanced(cursor);
        }

        // The track after the seam must not repeat the one just heard.
        Assert.NotEqual(cursor.CurrentIndex, nav.PeekNext(cursor)!.Value.Index);
    }

    [Fact]
    public void PeekPrevious_WalksBackTheHeardOrder()
    {
        var nav = new ShuffleNavigator(new Random(7));
        var cursor = new PlaybackCursor(Tracks(5), 0);
        nav.OnCollectionChanged(cursor);

        // Play forward two, remembering what was heard: [0, a, b].
        var heard = new List<int>
        {
            0
        };
        for (var i = 0; i < 2; i++)
        {
            var n = nav.PeekNext(cursor)!.Value;
            cursor = cursor with
            {
                CurrentIndex = n.Index
            };
            nav.OnAdvanced(cursor);
            heard.Add(n.Index);
        }

        // Previous walks the heard order back: b -> a -> 0, then null (start of history).
        var prev1 = nav.PeekPrevious(cursor);
        Assert.Equal(heard[1], prev1!.Value.Index);
        cursor = cursor with
        {
            CurrentIndex = prev1.Value.Index
        };
        nav.OnMovedBack(cursor);

        var prev2 = nav.PeekPrevious(cursor);
        Assert.Equal(heard[0], prev2!.Value.Index);
        cursor = cursor with
        {
            CurrentIndex = prev2.Value.Index
        };
        nav.OnMovedBack(cursor);

        Assert.Null(nav.PeekPrevious(cursor));
    }

    [Fact]
    public void PeekPrevious_AtStartOfHistory_ReturnsNull()
    {
        var nav = new ShuffleNavigator(new Random(2));
        var cursor = new PlaybackCursor(Tracks(4), 0);
        nav.OnCollectionChanged(cursor);

        Assert.Null(nav.PeekPrevious(cursor));
    }

    [Fact]
    public void HasPrevious_TracksHeardHistory()
    {
        var nav = new ShuffleNavigator(new Random(2));
        var cursor = new PlaybackCursor(Tracks(4), 0);
        nav.OnCollectionChanged(cursor);

        // Fresh shuffle: nothing heard yet, so the previous button should be greyed.
        Assert.False(nav.HasPrevious(cursor));

        // Advance once — now there is a track to go back to.
        var n = nav.PeekNext(cursor)!.Value;
        cursor = cursor with
        {
            CurrentIndex = n.Index
        };
        nav.OnAdvanced(cursor);
        Assert.True(nav.HasPrevious(cursor));

        // Walk back to the start — greyed again.
        cursor = cursor with
        {
            CurrentIndex = nav.PeekPrevious(cursor)!.Value.Index
        };
        nav.OnMovedBack(cursor);
        Assert.False(nav.HasPrevious(cursor));
    }

    [Fact]
    public void ExternalJump_IsRecordedAsHeard_PreservingHistory()
    {
        var nav = new ShuffleNavigator(new Random(9));
        var cursor = new PlaybackCursor(Tracks(5), 0);
        nav.OnCollectionChanged(cursor);

        // Advance once (heard: 0 -> a).
        var a = nav.PeekNext(cursor)!.Value;
        cursor = cursor with
        {
            CurrentIndex = a.Index
        };
        nav.OnAdvanced(cursor);

        // The user clicks an arbitrary track the navigator did not propose. It becomes the latest heard
        // track, so "previous" walks back to where we were before the click, not into a wiped history.
        var jumped = cursor with
        {
            CurrentIndex = (a.Index + 1) % 5
        };
        Assert.Equal(a.Index, nav.PeekPrevious(jumped)!.Value.Index);
    }

    [Fact]
    public void History_SurvivesTheSeam_OnAShortPlaylist()
    {
        // Regression: on a 4-track playlist the shuffle cycle is exhausted every 4 tracks. Crossing that
        // seam must NOT wipe the heard history — previous has to walk back further than the current cycle.
        const int count = 4;
        var nav = new ShuffleNavigator(new Random(11));
        var cursor = new PlaybackCursor(Tracks(count), 0);
        nav.OnCollectionChanged(cursor);

        // Play forward well past one full cycle, recording everything heard.
        var heard = new List<int>
        {
            0
        };
        for (var i = 0; i < 6; i++)
        {
            var n = nav.PeekNext(cursor)!.Value;
            cursor = cursor with
            {
                CurrentIndex = n.Index
            };
            nav.OnAdvanced(cursor);
            heard.Add(n.Index);
        }

        // Now walk all the way back — every step must match the heard order in reverse, across the seam.
        for (var i = heard.Count - 2; i >= 0; i--)
        {
            var prev = nav.PeekPrevious(cursor);
            Assert.NotNull(prev);
            Assert.Equal(heard[i], prev!.Value.Index);
            cursor = cursor with
            {
                CurrentIndex = prev.Value.Index
            };
            nav.OnMovedBack(cursor);
        }

        // Back at the very first track — no history before it.
        Assert.Null(nav.PeekPrevious(cursor));
    }

    [Fact]
    public void History_IsBoundedToTheCap()
    {
        // Playing far more tracks than the history cap must not let "previous" walk back indefinitely: the
        // oldest heard tracks fall off. Walk back until it runs dry and count the steps.
        var nav = new ShuffleNavigator(new Random(13));
        var cursor = new PlaybackCursor(Tracks(4), 0);
        nav.OnCollectionChanged(cursor);

        for (var i = 0; i < 600; i++)
        {
            var n = nav.PeekNext(cursor)!.Value;
            cursor = cursor with
            {
                CurrentIndex = n.Index
            };
            nav.OnAdvanced(cursor);
        }

        var back = 0;
        while (nav.PeekPrevious(cursor) is { } prev)
        {
            cursor = cursor with
            {
                CurrentIndex = prev.Index
            };
            nav.OnMovedBack(cursor);
            back++;
        }

        // Deep, but bounded — nowhere near the 600 tracks played.
        Assert.InRange(back, 1, 250);
    }

    [Fact]
    public void OnCollectionChanged_ResetsHistory()
    {
        var nav = new ShuffleNavigator(new Random(4));
        var cursor = new PlaybackCursor(Tracks(5), 0);
        nav.OnCollectionChanged(cursor);

        var n = nav.PeekNext(cursor)!.Value;
        cursor = cursor with
        {
            CurrentIndex = n.Index
        };
        nav.OnAdvanced(cursor);
        Assert.NotNull(nav.PeekPrevious(cursor));

        // A collection change starts a fresh shuffle anchored at the current track — history is gone.
        nav.OnCollectionChanged(cursor);
        Assert.Null(nav.PeekPrevious(cursor));
    }

    [Fact]
    public void SingleTrackCollection_LoopsItself()
    {
        var tracks = Tracks(1);
        var nav = new ShuffleNavigator(new Random(1));
        var cursor = new PlaybackCursor(tracks, 0);
        nav.OnCollectionChanged(cursor);

        Assert.Equal(0, nav.PeekNext(cursor)!.Value.Index);
    }

    // ── Loop off (LoopMode.Off) ──────────────────────────────────────────────
    // A played-out shuffle order stops instead of extending, so shuffling a set with repeat off plays each
    // track once and then halts at end-of-collection.

    [Fact]
    public void LoopOff_PeekNext_AtEndOfCycle_ReturnsNull()
    {
        const int count = 4;
        var nav = new ShuffleNavigator(new Random(5))
        {
            Loop = false
        };
        var cursor = new PlaybackCursor(Tracks(count), 0);
        nav.OnCollectionChanged(cursor);

        // Play out the whole cycle: from the start track, count-1 advances reach the last unheard track.
        for (var i = 0; i < count - 1; i++)
        {
            var n = nav.PeekNext(cursor)!.Value;
            cursor = cursor with
            {
                CurrentIndex = n.Index
            };
            nav.OnAdvanced(cursor);
        }

        // The order is exhausted and loop is off — no fresh block, so the peek past the end stops playback.
        Assert.Null(nav.PeekNext(cursor));
    }

    [Fact]
    public void LoopOff_PeekNext_MidCycle_StillAdvances()
    {
        var nav = new ShuffleNavigator(new Random(5))
        {
            Loop = false
        };
        var cursor = new PlaybackCursor(Tracks(4), 0);
        nav.OnCollectionChanged(cursor);

        // Still tracks left in the cycle — loop-off only bites at the seam, not mid-order.
        Assert.NotNull(nav.PeekNext(cursor));
    }

    [Fact]
    public void LoopOff_SingleTrackCollection_StopsAfterItself()
    {
        var nav = new ShuffleNavigator(new Random(1))
        {
            Loop = false
        };
        var cursor = new PlaybackCursor(Tracks(1), 0);
        nav.OnCollectionChanged(cursor);

        Assert.Null(nav.PeekNext(cursor));
    }

    [Fact]
    public void SeededOrder_IsReproducible()
    {
        // Same seed, same collection, same start ⇒ identical visiting order.
        Assert.Equal(
            PlayForward(new Random(42), 6, 0, 5),
            PlayForward(new Random(42), 6, 0, 5));
    }
}