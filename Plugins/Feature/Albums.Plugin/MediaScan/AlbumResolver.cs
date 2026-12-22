// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Aurena.Core.Models;

namespace Albums.Plugin.MediaScan;

// Finds the album a scanned folder belongs to, or starts a new one, then brings it up to date with the
// folder's album sidecar. The sidecar (written before any file is scanned) is the authoritative source for
// album-level metadata; the folder name and its parent are the fallback.
internal static class AlbumResolver
{
    // Whether the album was created by this call, so the caller knows to announce it as new.
    public static async Task<(Album Album, bool Added)> FindOrCreateAsync(
        IAlbumWriter albumRepository,
        MediaPool pool,
        string absoluteDirectory,
        AlbumSidecar? sidecar)
    {
        var relativeDirectory = pool.ToRelative(absoluteDirectory);
        var album = await albumRepository.FindTrackedAlbumByLocationAsync(pool.Id, relativeDirectory);
        if (album is not null)
        {
            return (album, false);
        }

        var directory = new DirectoryInfo(absoluteDirectory);
        var name = sidecar?.ReleaseName is { Length: > 0 } releaseName ? releaseName : directory.Name;
        var artist = sidecar?.ArtistName is { Length: > 0 } artistName ? artistName : directory.Parent?.Name ?? "Unknown";

        // The artist FK is resolved and stamped by AddOrUpdateAsync from album.Artist; no need to
        // resolve it here.
        return (new Album(name, artist, AlbumSidecarYear.Of(sidecar))
        {
            MediaPoolId = pool.Id,
            DirectoryPath = relativeDirectory,
            DateAdded = Directory.GetCreationTime(absoluteDirectory)
        }, true);
    }

    // Year, release group and genres follow the sidecar on every scan; name and artist are taken from it
    // only when the album is created. A sidecar that says nothing about a field leaves the stored value alone.
    public static void ApplySidecar(Album album, AlbumSidecar? sidecar, string absoluteDirectory)
    {
        var year = AlbumSidecarYear.Of(sidecar);
        if (year > 0)
        {
            album.Year = year;
        }

        if (sidecar is not null)
        {
            if (!string.IsNullOrEmpty(sidecar.MbReleaseGroupId))
            {
                album.MbReleaseGroupId = sidecar.MbReleaseGroupId;
            }

            if (sidecar.Genres.Count > 0)
            {
                album.Genres = sidecar.Genres;
            }
        }

        if (album.DateAdded == default)
        {
            album.DateAdded = Directory.GetCreationTime(absoluteDirectory);
        }
    }
}
