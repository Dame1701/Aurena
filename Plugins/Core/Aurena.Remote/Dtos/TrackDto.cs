// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Remote.Dtos;

public record TrackDto(
    string Id,
    string Name,
    int Index,
    int DiscNumber,
    double DurationSeconds);