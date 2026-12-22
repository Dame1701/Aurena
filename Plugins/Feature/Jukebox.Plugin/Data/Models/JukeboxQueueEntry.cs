// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Jukebox.Plugin.Data.Models;

// Persistence shape for one queued jukebox entry. Mirrors the Core JukeboxEntry record (the runtime
// type) plus a Position column for ordering, kept separate so the Core record stays EF-free. The
// now-playing entry is persisted as Position 0 (see JukeboxService): after a crash nothing is
// actually playing, so on reload the whole ordered set becomes the queue and the ex-now-playing
// track replays from the start when the jukebox next activates.
internal sealed class JukeboxQueueEntry
{
    public Guid Id { get; set; } // == JukeboxEntry.EntryId
    public string UserId { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public Guid CollectionId { get; set; }
    public int TrackIndex { get; set; }
    public string TrackTitle { get; set; } = string.Empty;
    public string? Artist { get; set; }
    public string? CollectionName { get; set; }
    public string? ArtworkPath { get; set; }
    public double? DurationSeconds { get; set; }
    public DateTime AddedAt { get; set; }
    public int Position { get; set; }
}