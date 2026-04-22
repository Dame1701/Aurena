// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Jukebox;

[MessagePackObject(true)]
public record JukeboxEntry(
    Guid EntryId,
    string UserId,
    string Username,
    Guid CollectionId,
    int TrackIndex,
    string TrackTitle,
    string? Artist,
    string? CollectionName,
    double? DurationSeconds,
    DateTime AddedAt);
