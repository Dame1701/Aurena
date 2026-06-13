// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Remote.Dtos;

public record PlaybackStateDto(
    string State,
    int TrackIndex,
    string? TrackName,
    string? CollectionName,
    string? Artist,
    float Position,
    double? DurationSeconds);