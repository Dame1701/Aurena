// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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