// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Remote.Dtos;

public record TrackCollectionDto(
    string Id,
    string Name,
    string Artist,
    uint Year,
    string? ArtworkUrl,
    TrackDto[] Tracks);
