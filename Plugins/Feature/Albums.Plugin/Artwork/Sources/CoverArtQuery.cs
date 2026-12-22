// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Albums.Plugin.Artwork.Sources;

// What is known about the album whose cover art is wanted. Each source takes what it can use: the MusicBrainz ids
// for the Cover Art Archive, the name candidates for the vendors that search by name, the folder for the folder
// image.
internal sealed record CoverArtQuery(
    string AlbumDirectory,
    string? MbReleaseId,
    string? MbReleaseGroupId,
    ImmutableArray<(string Album, string Artist)> NameCandidates)
{
    // The album's name spelt both ways round ("&" / "and") and, when the folder is named differently, the folder's
    // name too, each paired with each spelling of the artist: the spellings a vendor might know it by.
    public static CoverArtQuery For(string albumName, string artist, string albumDirectory,
        string? mbReleaseId, string? mbReleaseGroupId)
    {
        var folderName = Path.GetFileName(albumDirectory.TrimEnd(Path.DirectorySeparatorChar));
        IEnumerable<string> albumNames = CoverArtNames.Variants(albumName);
        if (!string.Equals(folderName, albumName, StringComparison.OrdinalIgnoreCase))
        {
            albumNames = albumNames.Concat(CoverArtNames.Variants(folderName));
        }

        var artists = CoverArtNames.Variants(artist);
        return new CoverArtQuery(
            albumDirectory,
            mbReleaseId is { Length: > 0 } ? mbReleaseId : null,
            string.IsNullOrEmpty(mbReleaseGroupId) ? null : mbReleaseGroupId,
            [.. albumNames.SelectMany(album => artists.Select(a => (album, a)))]);
    }
}
