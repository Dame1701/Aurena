// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The Shuffle play mode. Models the shuffle as a materialised sequence of the collection's indices (_order)
// plus a cursor into it (_position): everything left of the cursor is the order actually heard, everything
// right is still to come. That is what makes "previous" walk back the *heard* order (D1) rather than jump to
// index-1 or a fresh random pick.
//
// When a cycle is exhausted the order is EXTENDED with a fresh shuffled block (not regenerated), so shuffle
// is endless while the heard history to the left survives the seam — walking back across a cycle boundary
// keeps working. History is bounded to MaxHistory entries so a long-running session can't grow _order without
// limit; the oldest heard tracks fall off the front.
//
// _position is carried, not reconstructed: OnAdvanced/OnMovedBack step it as the audio service commits each
// move, so a collection holding the same track id twice never has to be searched. The one move the navigator
// did not drive — the user clicking an arbitrary track — is recorded as the latest heard track
// (EnsureConsistent), preserving the history behind it.
//
// Not thread-safe by construction: peeks (preload / previous-enabled checks) and commits can arrive from
// different threads, so every access takes _lock.
internal sealed class ShuffleNavigator(Random random) : ITrackNavigator
{
    // Cap on remembered back-history (entries kept behind the cursor). Beyond this the oldest heard tracks
    // are forgotten — far more than any listener walks back, and it bounds _order's growth over a long run.
    private const int MaxHistory = 200;

    private readonly Lock _lock = new();
    private readonly List<int> _order = [];

    // The size of the collection _order was built against — lets a genuine size change be detected even though
    // _order itself grows past the collection size as cycles are appended.
    private int _collectionCount;
    private int _position;

    // When true (LoopMode.All) an exhausted shuffle order is extended with a fresh block so shuffle is endless.
    // When false (LoopMode.Off) the order is a hard stop — once the materialised order is played out, PeekNext
    // returns null so the engine's next slot empties and playback stops. Set by the audio service when the loop
    // mode changes; defaults to endless so a bare navigator behaves as the historical Shuffle mode did.
    public bool Loop { get; set; } = true;

    public NextTrackSelection? PeekNext(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            var count = cursor.OrderedTracks.Count;
            if (count == 0)
            {
                return null;
            }

            // A single-track collection has only itself to play next — with loop on, replay it like Repeat
            // would; with loop off there is nothing after it, so playback stops.
            if (count == 1)
            {
                return Loop ? Selection(cursor, 0) : null;
            }

            EnsureConsistent(cursor);

            // Ran off the end of the materialised order. With loop on, append a fresh shuffled block so
            // shuffle is endless, WITHOUT discarding the heard history to its left (that history is what
            // "previous" walks); the new block never opens on the just-heard track, so there's no repeat at
            // the seam. With loop off, the order is a hard stop — nothing after the last unheard track.
            if (_position + 1 >= _order.Count)
            {
                if (!Loop)
                {
                    return null;
                }

                Extend();
            }

            return Selection(cursor, _order[_position + 1]);
        }
    }

    public NextTrackSelection? PeekPrevious(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            if (cursor.OrderedTracks.Count == 0)
            {
                return null;
            }

            EnsureConsistent(cursor);

            // Nothing heard before the current track yet (start of the order, or history trimmed to here).
            return _position <= 0 ? null : Selection(cursor, _order[_position - 1]);
        }
    }

    // Pure query for the transport's previous-button gate: there's a previous only when the cursor has heard
    // history behind it. Doesn't re-anchor (unlike PeekPrevious), so it's safe to call off the playback lane.
    public bool HasPrevious(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            return _position > 0;
        }
    }

    public void OnAdvanced(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            if (_position + 1 < _order.Count)
            {
                _position++;
            }

            TrimHistory();
        }
    }

    public void OnMovedBack(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            if (_position > 0)
            {
                _position--;
            }
        }
    }

    public void OnCollectionChanged(PlaybackCursor cursor)
    {
        lock (_lock)
        {
            Regenerate(cursor);
        }
    }

    // Re-establishes the invariant _order[_position] == cursor.CurrentIndex before a peek. Holds already for
    // moves the navigator drove (OnAdvanced/OnMovedBack stepped _position in lock-step with the commit). A
    // collection whose size changed out from under us starts fresh; a same-size cursor that moved to an
    // unproposed track (the user clicked one) is recorded as the latest heard track so history is preserved.
    private void EnsureConsistent(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        if (count != _collectionCount || _order.Count == 0 || (uint)_position >= (uint)_order.Count)
        {
            Regenerate(cursor);
            return;
        }

        if (_order[_position] != cursor.CurrentIndex)
        {
            // Drop the unheard upcoming tail (that shuffle plan is void now the user jumped elsewhere) and
            // record the clicked track as the latest heard, so "previous" walks back to where we just were.
            _order.RemoveRange(_position + 1, _order.Count - (_position + 1));
            _order.Add(cursor.CurrentIndex);
            _position = _order.Count - 1;
            TrimHistory();
        }
    }

    // Starts a fresh shuffle for a new (or resized) collection: the current track pinned at the front, its
    // heard-history reset, the rest of the collection shuffled after it.
    private void Regenerate(PlaybackCursor cursor)
    {
        var count = cursor.OrderedTracks.Count;
        _collectionCount = count;
        _order.Clear();
        _position = 0;
        if (count == 0)
        {
            return;
        }

        _order.Add(cursor.CurrentIndex);
        _order.AddRange(Enumerable.Range(0, count)
            .Where(i => i != cursor.CurrentIndex)
            .OrderBy(_ => random.Next()));
    }

    // Appends a fresh shuffled permutation of the whole collection after the current cycle, avoiding an
    // immediate repeat of the just-heard track across the seam. Caller holds _lock and _position is the end.
    private void Extend()
    {
        var current = _order[_position];
        var block = Enumerable.Range(0, _collectionCount).OrderBy(_ => random.Next()).ToList();
        if (block[0] == current)
        {
            (block[0], block[1]) = (block[1], block[0]);
        }

        _order.AddRange(block);
    }

    // Bounds the history behind the cursor: drops oldest entries from the front so at most MaxHistory remain
    // to the left. Front entries are pure history, so dropping them only limits how far back "previous" can
    // walk; it never touches upcoming tracks or the current position's forward view.
    private void TrimHistory()
    {
        var excess = _position - MaxHistory;
        if (excess > 0)
        {
            _order.RemoveRange(0, excess);
            _position -= excess;
        }
    }

    private static NextTrackSelection Selection(PlaybackCursor cursor, int index)
        => new(cursor.OrderedTracks[index], index);
}