// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Data.Models;

// Immutable value copy of a PlaylistTrack row: identity plus the denormalised display columns. It is what
// a playlist snapshot and a save command carry instead of the mutable PlaylistTrack entity, so no live row
// ever crosses a boundary. Keeping the row Id lets a save round-trip preserve each row's identity, so the
// repository diffs in place rather than deleting and re-inserting every row.
internal sealed record PlaylistTrackSnapshot(
    PlaylistTrackId Id,
    SourceId SourceId,
    string TrackId,
    int Index,
    string Name,
    string ArtistName,
    string AlbumName,
    long DurationTicks,
    int TrackNumber)
{
    public static PlaylistTrackSnapshot From(PlaylistTrack row) => new(
        row.Id,
        row.SourceId,
        row.TrackId,
        row.Index,
        row.Name,
        row.ArtistName,
        row.AlbumName,
        row.DurationTicks,
        row.TrackNumber);

    // A new row (fresh identity) describing a just-added track, capturing its display facts — the value
    // equivalent of PlaylistTrack.Describing for building a save straight from a resolved track.
    public static PlaylistTrackSnapshot Describing(ITrack track, int index) => new(
        PlaylistTrackId.Generate(),
        track.SourceId,
        track.Id.ToString(),
        index,
        track.Name,
        (track as IDescribedTrack)?.ArtistName ?? string.Empty,
        (track as IDescribedTrack)?.AlbumName ?? string.Empty,
        track.Duration.Ticks,
        track.Index);

    // Rehydrates a detached PlaylistTrack for the repository. Called on the lane, never shared.
    public PlaylistTrack ToPlaylistTrack() => new(SourceId, TrackId)
    {
        Id = Id,
        Index = Index,
        Name = Name,
        ArtistName = ArtistName,
        AlbumName = AlbumName,
        DurationTicks = DurationTicks,
        TrackNumber = TrackNumber
    };
}
