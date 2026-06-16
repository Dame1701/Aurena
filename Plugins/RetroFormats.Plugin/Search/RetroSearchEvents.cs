// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Search;

// Request to search the retro library. Domain command — consumed only by RetroMediaLibrary in this
// assembly (the host triggers search by calling plugin.PerformSearch directly, not via a shared event).
internal sealed record RetroLibrarySearchItemsEvent(MediaLibraryId Id, string SearchTerms)
    : AppEvent, IDomainEvent, IAppCommand;

internal sealed record RetroCollectionSearchResultsEvent(List<RetroCollectionSummary> Collections)
    : AppEvent, IDomainEvent;

internal sealed record RetroTrackSearchResult(RetroTrack Track, RetroCollectionSummary Collection);

internal sealed record RetroTrackSearchResultsEvent(List<RetroTrackSearchResult> Results)
    : AppEvent, IDomainEvent;
