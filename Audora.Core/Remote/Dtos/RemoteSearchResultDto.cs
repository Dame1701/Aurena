// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Remote.Dtos;

public record RemoteSearchResult(
    string Id,
    string Type,
    string Title,
    string? Artist,
    string? Subtitle,
    string? CollectionId = null);