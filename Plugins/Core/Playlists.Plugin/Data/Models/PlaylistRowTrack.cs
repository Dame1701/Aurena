// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

// The playable/display projection of a PlaylistTrack: identity plus display facts read straight from the
// row's denormalised columns, with FilePath filled in lazily at playback. Replaces the old per-row
// resolved ITrack — display no longer requires hitting the owning plugin; only the path does.
public sealed class PlaylistRowTrack : IDescribedTrack
{
    private readonly PlaylistTrack _row;

    public PlaylistRowTrack(PlaylistTrack row)
    {
        _row = row;
        Id = TrackId.TryParse(row.TrackId, out var id) ? id : default;
    }

    public TrackId Id { get; }

    public SourceId SourceId => _row.SourceId;
    public string Name => _row.Name;
    public int Index => _row.TrackNumber;
    public int DiscNumber => 0;
    public TimeSpan Duration => TimeSpan.FromTicks(_row.DurationTicks);

    // Always empty: a playlist row never carries its own path. An album track's in-memory path is
    // pool-relative and this row has no MediaPoolId to resolve it, so AudioPlayService resolves the path
    // on demand through the owning source at the load/preroll boundary — a playlist resolves no paths up
    // front. Kept as a member to satisfy ITrack; the empty value is what signals "resolve me".
    public string FilePath => string.Empty;

    public int SubsongIndex => 0;

    public string AlbumName => _row.AlbumName;
    public string ArtistName => _row.ArtistName;
}