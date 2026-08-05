// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Events;

// A matched subsong paired with a frozen view of its collection, produced by the retro global-search
// provider (RetroTrackSnapshot + the collection summary — no live entity).
internal sealed record RetroTrackSearchResult(RetroTrackSnapshot Track, RetroCollectionSummary Collection);