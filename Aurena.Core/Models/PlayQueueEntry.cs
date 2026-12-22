// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Models;

// Persistence shape for one "Up Next" entry, so the queue survives a relaunch. Self-contained: it stores the
// queued track's own identity and playable data rather than a reference into a library collection, so an entry
// restores even when its track lives nowhere a store could re-hydrate it (an imported/attached playlist track).
// Position orders the queue; CollectionId/CollectionName preserve the "from …" label the panel shows.
public sealed class PlayQueueEntry
{
    public Guid EntryId { get; set; }

    public int Position { get; set; }

    public Guid CollectionId { get; set; }

    public string CollectionName { get; set; } = string.Empty;

    public SourceId SourceId { get; set; }

    public TrackId TrackId { get; set; }

    public string TrackName { get; set; } = string.Empty;

    // The media pool the track's FilePath is relative to (default for URL-backed/absolute tracks). Kept so the
    // restored track resolves to an absolute path through the pool at play time, exactly like a live track —
    // FilePath is stored pool-relative, never as an absolute path.
    public MediaPoolId MediaPoolId { get; set; }

    // The pool-relative path (resolved via MediaPoolId at play time), or an absolute/URL path for a track with
    // no pool.
    public string FilePath { get; set; } = string.Empty;

    public long DurationTicks { get; set; }

    public int SubsongIndex { get; set; }
}