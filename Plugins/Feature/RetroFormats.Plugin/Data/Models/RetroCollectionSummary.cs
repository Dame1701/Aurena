// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

// Track-less read model for the library grid: carries everything a tile shows (name, the per-tile
// track count, the distinct machines it spans for the artwork tiling, and the distinct chiptune formats
// it contains) without materializing any RetroTrack. Deliberately has no Tracks member, so it cannot be
// mistaken for a playable collection — the open path hydrates the real entity on demand. Rides the bus on
// RetroCollectionsAddedEvent, so every member is immutable (Platforms is an ImmutableArray of a value-type
// enum; Formats an ImmutableArray of string labels). Platforms and Formats together drive the grid's
// machine/format filter facets.
internal sealed record RetroCollectionSummary(
    RetroCollectionId Id,
    string Name,
    string? CustomName,
    string? CustomArtist,
    string? CustomYear,
    string DirectoryPath,
    MediaPoolId? MediaPoolId,
    int TrackCount,
    ImmutableArray<ComputerPlatform> Platforms,
    ImmutableArray<string> Formats);