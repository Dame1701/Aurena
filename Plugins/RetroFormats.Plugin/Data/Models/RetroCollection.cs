// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

public sealed class RetroCollection
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? CustomName { get; set; }
    public string? CustomArtist { get; set; }
    public string? CustomYear { get; set; }
    public string DirectoryPath { get; set; } = string.Empty;
    public MediaPoolId? MediaPoolId { get; set; }
    public List<RetroTrack> Tracks { get; set; } = [];
}