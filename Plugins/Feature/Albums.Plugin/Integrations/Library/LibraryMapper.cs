// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Integrations.Library;

// Translates the plugin's rows and entities into the seam's neutral Library* DTOs. Pure: the file's path and size
// are decided by the caller, so mapping a page never touches the file system.
internal static class LibraryMapper
{
    public static LibraryAlbum ToAlbum(AlbumSummaryRow row)
        => new(
            row.Id.ToString(),
            row.Name,
            row.ArtistName ?? string.Empty,
            row.ArtistId.ToString(),
            row.TrackCount,
            (int)row.TrackDurations.Sum(d => d.TotalSeconds),
            row.Year,
            row.DateAdded,
            row.Genres,
            row.MbReleaseGroupId);

    public static LibraryAlbum ToAlbum(Models.Album album)
        => new(
            album.Id.ToString(),
            album.Name,
            album.Artist,
            album.ArtistId.ToString(),
            album.Tracks.Count,
            (int)album.Tracks.Sum(t => t.Duration.TotalSeconds),
            album.Year,
            album.DateAdded,
            album.Genres,
            album.MbReleaseGroupId);

    public static LibrarySong ToSong(Models.AlbumTrack track, Models.Album album, string filePath, long sizeBytes)
        => new(
            track.Id.ToString(),
            track.Name,
            album.Artist,
            album.ArtistId.ToString(),
            album.Artist,
            album.Name,
            album.Id.ToString(),
            filePath,
            album.Year,
            (int)track.Duration.TotalSeconds,
            track.Index,
            track.DiscNumber,
            album.DateAdded,
            album.Genres,
            track.MbRecordingId,
            sizeBytes);
}
