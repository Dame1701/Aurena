// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Aurena.Core.Abstractions;

namespace Albums.Plugin.Search;

// A matched track paired with a frozen view of its album, produced by the album global-search provider.
// Both fields are deeply immutable: the album is frozen to an AlbumSnapshot, and the track is frozen at
// construction (Freeze()) to a by-value snapshot. The track stays typed on the read-only ITrack surface
// because a result row can double as an in-process drag payload (DataFormat<ITrack>) — it must be an
// ITrack instance, just never the live AlbumTrack.
internal sealed record TrackSearchResult
{
    public TrackSearchResult(ITrack track, AlbumSnapshot album)
    {
        Track = track.Freeze();
        Album = album;
    }

    public ITrack Track { get; }

    public AlbumSnapshot Album { get; }
}