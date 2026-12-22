// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Playback;

namespace Aurena.Audio.Playback;

// The ordered "Up Next" queue behind IPlayQueue, and the state machine that plays it: drain the explicitly
// queued tracks, then resume the active collection exactly where it would have been had the queue never
// existed. It owns two pieces of state — the ordered entries and a frozen "context" cursor (the collection +
// index playing when the queue started) — and drives the inner play-mode navigator through them.
//
// Threading: every mutation runs on the audio service's serial lane (the enqueue/remove/clear command handlers
// and the QueueNavigator's peek/advance calls all reach it from that one lane), so the entries need no lock.
// Each mutation announces the new queue via PlayQueueChangedEvent and refreshes CurrentEntries — a single
// volatile snapshot the UI reads lock-free, the way the Jukebox exposes its queue.
//
// Golden invariant: with no entries and no frozen context, every operation delegates straight to the inner
// navigator — playback is byte-identical to having no queue.
internal sealed class PlayQueueService : IPlayQueue
{

    // The explicit "play next / add to queue" entries still to drain, head first. Each carries its own frozen
    // collection + index so a cross-collection entry advances gaplessly via the Phase 0 advance seam.
    private readonly List<QueuedTrack> _entries = new();
    private readonly IMemoryMessageBus _messageBus;

    // The collection + index playing when the queue became non-empty, frozen so the context resumes where it
    // would have been. Captured on the first head peek (still on the context track), held while the queue
    // drains, consulted once to resume, then cleared. null ⇒ no queue-induced context (pure passthrough).
    private PlaybackCursor? _context;

    // The current entries as self-contained persistence rows, refreshed alongside _snapshot. Read off-lane by
    // the persister, so likewise published through one volatile reference.
    private volatile IReadOnlyList<PlayQueueEntry> _persistRows = ImmutableArray<PlayQueueEntry>.Empty;

    // The current entries as an immutable display snapshot, refreshed on every mutation. Written on the serial
    // lane, read from the UI thread (CurrentEntries), so it is published through one volatile reference (the
    // immutable array is boxed once behind this reference — a value-type field could not be volatile).
    private volatile IReadOnlyList<PlayQueueEntrySnapshot> _snapshot = ImmutableArray<PlayQueueEntrySnapshot>.Empty;

    public PlayQueueService(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;
    }

    // The current entries as persistence rows (self-contained track data), for the persister to write. Read
    // off the serial lane through the volatile snapshot, so it is coherent without a lock.
    public IReadOnlyList<PlayQueueEntry> PersistRows => _persistRows;

    public bool HasEntries => _entries.Count > 0;

    public IReadOnlyList<PlayQueueEntrySnapshot> CurrentEntries => _snapshot;

    // Repopulates the queue from persisted entries at startup (each already rebuilt into a one-track collection
    // carrying its own track). Runs on the serial lane via the audio service; adds without freezing a context
    // or starting playback, so a restored queue simply waits to drain after whatever the user plays next.
    public void Restore(IEnumerable<(Guid EntryId, TrackCollectionSnapshot Collection, int Index)> entries)
    {
        foreach (var (entryId, collection, index) in entries)
        {
            if ((uint)index < (uint)collection.OrderedTracks.Count)
            {
                _entries.Add(new QueuedTrack(entryId, collection, index));
            }
        }

        PublishState();
    }

    // Drops the frozen context so the next head peek re-freezes at the current position. Called whenever the
    // audio service does a fresh, explicit load (the user starts a new album, clicks a track, a manual skip) —
    // that re-bases "the context the queue resumes to". The queue's own natural drain never routes through a
    // fresh load, so this only fires for genuine user/external (re)navigation, never mid-drain. Touches no
    // entries, so it raises no queue-changed notification.
    public void ResetContext() => _context = null;

    // Adds a track to the queue. Next jumps it to the front (the imminent next track); End appends it. Enqueuing
    // does not freeze the context here — that happens on the first head peek, while the context track is still
    // playing, so the frozen cursor is always the real current position rather than a possibly-stale read.
    public void Enqueue(TrackCollectionSnapshot collection, int index, QueuePosition position)
    {
        if ((uint)index >= (uint)collection.OrderedTracks.Count)
        {
            return;
        }

        var entry = new QueuedTrack(Guid.NewGuid(), collection, index);
        if (position == QueuePosition.Next)
        {
            _entries.Insert(0, entry);
        }
        else
        {
            _entries.Add(entry);
        }

        PublishState();
    }

    // Removes one queued entry by its stable id (the "Up Next" panel's remove gesture). A no-op for an unknown
    // id — a stale click after the entry already drained. Leaves the frozen context untouched.
    public void Remove(Guid entryId)
    {
        if (_entries.RemoveAll(e => e.EntryId == entryId) > 0)
        {
            PublishState();
        }
    }

    // Moves one queued entry beside another (the "Up Next" panel's drag gesture). Both ends are named by
    // their stable ids rather than by position, so a drag that raced the queue draining — the panel's view
    // is a snapshot, and the head can finish while a row is in flight — is dropped rather than applied to
    // whatever now occupies that index. Leaves the frozen context untouched.
    public void Move(Guid entryId, Guid targetEntryId, bool insertBefore)
    {
        var from = _entries.FindIndex(e => e.EntryId == entryId);
        var targetIndex = _entries.FindIndex(e => e.EntryId == targetEntryId);
        if (from < 0 || targetIndex < 0 || from == targetIndex)
        {
            return;
        }

        var to = insertBefore ? targetIndex : targetIndex + 1;

        // The entry comes out before it goes back in, so every position below it shifts up one.
        if (to > from)
        {
            to--;
        }

        if (to == from)
        {
            return;
        }

        var entry = _entries[from];
        _entries.RemoveAt(from);
        _entries.Insert(to, entry);
        PublishState();
    }

    // Removes and returns the head so the audio service can start it as a fresh load — used to kick off a
    // restored queue when nothing is playing (there is no current track for the normal peek/advance to run
    // from). false when the queue is empty. The started track becomes the new "current"; the rest drain after
    // it as usual.
    public bool TryDequeueHead(out TrackCollectionSnapshot collection, out int index)
    {
        if (_entries.Count == 0)
        {
            collection = null!;
            index = 0;
            return false;
        }

        var head = _entries[0];
        _entries.RemoveAt(0);
        collection = head.Collection;
        index = head.Index;
        PublishState();
        return true;
    }

    // Empties the queue (the panel's clear gesture). The frozen context is left in place, so playback resumes
    // where it would have been — clearing "Up Next" behaves as if the entries had never been queued.
    public void Clear()
    {
        if (_entries.Count == 0)
        {
            return;
        }

        _entries.Clear();
        PublishState();
    }

    // The track to play after the current one. While entries remain it is the queue head (freezing the context
    // on the first such peek); once drained it is the inner navigator's own next from the frozen context, with
    // the context collection reattached so the commit switches back to it; with neither, the inner navigator's
    // ordinary next (pure passthrough).
    public NextTrackSelection? PeekNext(ITrackNavigator inner, PlaybackCursor cursor)
    {
        if (_entries.Count > 0)
        {
            // First peek with a queue present: the context track is still playing, so this cursor is the exact
            // position to resume to once the queue drains. Freeze it (idempotent for later peeks).
            _context ??= cursor;
            return HeadSelection();
        }

        if (_context is { } context)
        {
            // Queue drained: hand back what the inner navigator would have played next from the frozen context,
            // carrying the context collection so the commit switches back to it gaplessly (the inner navigators
            // never set a collection themselves — a null there means "the one already playing", which is wrong
            // here since a queue entry from another collection may be playing).
            var resumed = inner.PeekNext(context);
            return resumed is { } r
                ? r with
                {
                    Collection = context.Collection
                }
                : null;
        }

        return inner.PeekNext(cursor);
    }

    // Commits the forward move a prior PeekNext proposed. Draining a queued head pops it and leaves the inner
    // navigator untouched (its cursor stays frozen at the context). Committing the resume steps the inner
    // navigator over the resumed track (so Shuffle's heard-history advances exactly once for the whole queue)
    // and clears the context, returning to pure passthrough.
    public void OnAdvanced(ITrackNavigator inner, PlaybackCursor cursor)
    {
        if (_entries.Count > 0)
        {
            _entries.RemoveAt(0);
            PublishState();
            return;
        }

        if (_context is { } context)
        {
            inner.OnAdvanced(context);
            _context = null;
            return;
        }

        inner.OnAdvanced(cursor);
    }

    // The queue head as a selection: its own track at its own index, carrying its frozen collection so a
    // cross-album head switches collection and index in one gapless step. Guarded at enqueue, so in range.
    private NextTrackSelection HeadSelection()
    {
        var head = _entries[0];
        return new NextTrackSelection(head.Collection.OrderedTracks[head.Index], head.Index, head.Collection);
    }

    // Refreshes the volatile display snapshot and announces the new queue. Runs on the serial lane, so the
    // UI (another lane) sees a coherent list and is told to rebuild.
    private void PublishState()
    {
        var snapshot = _entries.Select(entry =>
        {
            var track = entry.Collection.OrderedTracks[entry.Index];
            return new PlayQueueEntrySnapshot(entry.EntryId, track.Name, entry.Collection.Name, track.Duration);
        }).ToImmutableArray();
        _snapshot = snapshot;

        // The self-contained persistence rows: the queued track's own identity + playable data, so it restores
        // without re-hydrating a library collection (which may not exist for an imported/attached track).
        _persistRows = _entries.Select(entry =>
        {
            var track = entry.Collection.OrderedTracks[entry.Index];
            return new PlayQueueEntry
            {
                EntryId = entry.EntryId,
                CollectionId = entry.Collection.CollectionId,
                CollectionName = entry.Collection.Name,
                SourceId = track.SourceId,
                TrackId = track.Id,
                TrackName = track.Name,
                // Pool id + pool-relative path, so the entry restores to an absolute path via the pool at play
                // time (default for URL-backed/absolute tracks, which carry their full path).
                MediaPoolId = (track as IFileTrack)?.MediaPoolId ?? default,
                FilePath = track.FilePath,
                DurationTicks = track.Duration.Ticks,
                SubsongIndex = track.SubsongIndex
            };
        }).ToImmutableArray();

        _messageBus.Publish(new PlayQueueChangedEvent(snapshot));
    }

    // A single queued "play next / add to queue" entry: a stable id the UI removes by, plus the track's
    // position expressed as the frozen collection it lives in and its index into it — the pair the advance
    // seam adopts in one gapless step.
    private sealed record QueuedTrack(Guid EntryId, TrackCollectionSnapshot Collection, int Index);
}