// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace RemoteWeb.Plugin.Dtos;

public record TrackCollectionDto(
    string Id,
    string Name,
    string Artist,
    uint Year,
    string? ArtworkUrl,
    TrackDto[] Tracks);