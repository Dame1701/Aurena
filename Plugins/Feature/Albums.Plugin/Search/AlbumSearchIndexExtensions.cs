// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Search;

// Composed over the index port so the library's event handlers, the scan session's completion and the
// index builder share the crash-safety ordering below in exactly one place.
internal static class AlbumSearchIndexExtensions
{
    // Tracks are committed before the album doc so the album doc serves as a "fully indexed" marker.
    // BuildIndexAsync's resume skips an album only when its doc is present (GetIndexedAlbumIds), and
    // these are two separate Lucene commits — so a crash between them must leave the album ABSENT, not
    // present-with-missing-tracks. Indexing tracks first guarantees that: the worst a crash leaves is
    // tracks-without-album, which the resume re-indexes in full next launch.
    public static void IndexAlbums(this IAlbumSearchIndex searchService, IEnumerable<Models.AlbumSnapshot> albums)
    {
        var list = albums.ToList();
        searchService.AddTracksToSearchIndex(list.SelectMany(a => a.OrderedTracks.Select(t => (t, a))));
        searchService.AddAlbumsToSearchIndex(list);
    }
}