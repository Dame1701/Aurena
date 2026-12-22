// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Jukebox.Plugin.Jukebox;

internal record JukeboxEntry(
    Guid EntryId,
    string UserId,
    string Username,
    Guid CollectionId,
    int TrackIndex,
    string TrackTitle,
    string? Artist,
    string? CollectionName,
    // Local cover-artwork file (null for sources without one, e.g. retro). Snapshotted at add-time so the
    // queue renders without resolving the live collection. Server-side only — web clients fetch art via
    // the /api/artwork/{collectionId} URL, so it is excluded from the serialized state.
    [property: JsonIgnore] string? ArtworkPath,
    double? DurationSeconds,
    DateTime AddedAt);