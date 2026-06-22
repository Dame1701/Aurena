// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Events;

internal sealed record RetroCollectionSearchResultsEvent(List<RetroCollectionSummary> Collections)
    : AppEvent, IDomainEvent;
