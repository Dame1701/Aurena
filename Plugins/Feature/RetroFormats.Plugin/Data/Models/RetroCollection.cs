// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

internal sealed class RetroCollection
{
    public RetroCollectionId Id { get; set; } = RetroCollectionId.Generate();
    public string Name { get; set; } = string.Empty;
    public string? CustomName { get; set; }
    public string? CustomArtist { get; set; }
    public string? CustomYear { get; set; }
    public string DirectoryPath { get; set; } = string.Empty;
    public MediaPoolId? MediaPoolId { get; set; }
    public List<RetroTrack> Tracks { get; set; } = [];

    // A shallow copy carrying the same identity and metadata but a different subsong set — used to present a
    // filtered view of a loaded collection without disturbing the original. The RetroTrack instances are
    // shared, so an edit applied to a track shows through both views.
    public RetroCollection WithTracks(List<RetroTrack> tracks) => new()
    {
        Id = Id,
        Name = Name,
        CustomName = CustomName,
        CustomArtist = CustomArtist,
        CustomYear = CustomYear,
        DirectoryPath = DirectoryPath,
        MediaPoolId = MediaPoolId,
        Tracks = tracks
    };
}