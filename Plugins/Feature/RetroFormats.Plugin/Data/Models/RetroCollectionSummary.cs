// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// Track-less read model for the library grid: carries everything a tile shows (name + the per-tile
// track count) without materializing any RetroTrack. Deliberately has no Tracks member, so it cannot
// be mistaken for a playable collection — the open path hydrates the real entity on demand.
internal sealed record RetroCollectionSummary(
    RetroCollectionId Id,
    string Name,
    string? CustomName,
    string? CustomArtist,
    string? CustomYear,
    string DirectoryPath,
    MediaPoolId? MediaPoolId,
    int TrackCount);