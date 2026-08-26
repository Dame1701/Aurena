// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// Track-less read model for the library grid: carries everything a tile shows (name, the per-tile
// track count, and the distinct machines it spans for the artwork tiling) without materializing any
// RetroTrack. Deliberately has no Tracks member, so it cannot be mistaken for a playable collection —
// the open path hydrates the real entity on demand. Rides the bus on RetroCollectionsAddedEvent, so
// every member is immutable (Platforms is an ImmutableArray of a value-type enum).
internal sealed record RetroCollectionSummary(
    RetroCollectionId Id,
    string Name,
    string? CustomName,
    string? CustomArtist,
    string? CustomYear,
    string DirectoryPath,
    MediaPoolId? MediaPoolId,
    int TrackCount,
    ImmutableArray<ComputerPlatform> Platforms);