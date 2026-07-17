// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Search;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// Shared by the library's event handlers and the scan session's completion so the crash-safety ordering
// below lives in exactly one place.
internal static class AlbumSearchIndexing
{
    // Tracks are committed before the album doc so the album doc serves as a "fully indexed" marker.
    // BuildIndexAsync's resume skips an album only when its doc is present (GetIndexedAlbumIds), and
    // these are two separate Lucene commits — so a crash between them must leave the album ABSENT, not
    // present-with-missing-tracks. Indexing tracks first guarantees that: the worst a crash leaves is
    // tracks-without-album, which the resume re-indexes in full next launch.
    public static void Index(ISearchService searchService, IEnumerable<Models.AlbumSnapshot> albums)
    {
        var list = albums.ToList();
        searchService.AddTracksToSearchIndex(list.SelectMany(a => a.OrderedTracks.Select(t => (t, a))));
        searchService.AddAlbumsToSearchIndex(list);
    }
}