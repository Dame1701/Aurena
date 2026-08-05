// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Album.Plugin.Data.Models;

namespace Album.Plugin.Search;

// The raw album + track hits for a query, produced once by AlbumLibraryQueryService and consumed by both
// the in-app search (which publishes them as events) and the global-search provider (which maps them to
// GlobalSearchResults). Both fields are already frozen (AlbumSnapshot, and the track inside TrackSearchResult
// froze at construction), so nothing live escapes the query service's lane.
internal sealed record AlbumSearchResults(
    ImmutableArray<AlbumSnapshot> Albums,
    ImmutableArray<TrackSearchResult> Tracks);
