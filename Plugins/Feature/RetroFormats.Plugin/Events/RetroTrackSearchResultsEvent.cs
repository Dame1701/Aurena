// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Events;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Events;

internal sealed record RetroTrackSearchResult(RetroTrackSnapshot Track, RetroCollectionSummary Collection);

internal sealed record RetroTrackSearchResultsEvent(ImmutableArray<RetroTrackSearchResult> Results)
    : AppEvent, IDomainEvent;