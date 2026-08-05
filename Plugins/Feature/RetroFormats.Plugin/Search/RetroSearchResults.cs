// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Events;

namespace RetroFormats.Plugin.Search;

// The raw collection + subsong hits for a query, produced once by RetroMediaLibrary and consumed by both
// the in-app search (which publishes them as events) and the global-search provider (which maps them to
// GlobalSearchResults). Both fields are already frozen (RetroCollectionSummary is a read model, the track
// is a RetroTrackSnapshot), so nothing live escapes the library's lane.
internal sealed record RetroSearchResults(
    ImmutableArray<RetroCollectionSummary> Collections,
    ImmutableArray<RetroTrackSearchResult> Tracks);
