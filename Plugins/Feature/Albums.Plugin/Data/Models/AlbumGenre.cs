// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Data.Models;

// A normalised, queryable index of album genres. Album.Genres (a JSON-encoded list) stays the domain
// source of truth; these rows are rebuilt from it on every album save so the Subsonic genre endpoints
// can filter/group/page in SQL instead of loading the whole library. One row per (album, genre).
internal sealed class AlbumGenre
{
    public AlbumId AlbumId { get; set; }
    public string Name { get; set; } = string.Empty;
}