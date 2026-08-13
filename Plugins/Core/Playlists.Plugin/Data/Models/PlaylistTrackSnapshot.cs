// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Playlists.Plugin.Library;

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
    int TrackNumber,
    // Absolute path for an imported-playlist row (see PlaylistTrack.LinkedFilePath); null for every ordinary
    // row. Defaulted so the many library-track call sites are unaffected.
    string? LinkedFilePath = null)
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
        row.TrackNumber,
        row.LinkedFilePath);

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

    // A new imported row (fresh identity) linking straight to a file on disk. TrackId is a fresh generic
    // TrackId so it round-trips through PlaylistRowTrack.Id and ImportedTrackSource can map the row back at
    // playback; SourceId is the imported source. Display facts come from the .m3u8's #EXTINF (no tag read).
    // The album/track-number columns stay blank — an imported file carries no album context.
    public static PlaylistTrackSnapshot Linked(
        string filePath, int index, string name, string artistName, long durationTicks) => new(
        PlaylistTrackId.Generate(),
        ImportedTrackSource.Source,
        Aurena.Core.TypedIds.TrackId.Generate().ToString(),
        index,
        name,
        artistName,
        AlbumName: string.Empty,
        durationTicks,
        TrackNumber: 0,
        filePath);

    // Rehydrates a detached PlaylistTrack for the repository. Called on the lane, never shared.
    public PlaylistTrack ToPlaylistTrack() => new(SourceId, TrackId)
    {
        Id = Id,
        Index = Index,
        Name = Name,
        ArtistName = ArtistName,
        AlbumName = AlbumName,
        DurationTicks = DurationTicks,
        TrackNumber = TrackNumber,
        LinkedFilePath = LinkedFilePath
    };
}