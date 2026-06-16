// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed record RetroLibraryLoadedEvent : AppEvent, IDomainEvent;

// One streamed batch of track-less grid summaries. IsInitialBatch resets the grid (first batch of a
// load); later batches append. Domain event — carries a plugin-private summary type, consumed only
// within this assembly.
internal sealed record RetroCollectionsAddedEvent(
    List<RetroCollectionSummary> Collections, bool IsInitialBatch) : AppEvent, IDomainEvent;

internal sealed record RetroLibraryScanCompletedEvent(bool IsScanning) : AppEvent, IDomainEvent;


internal sealed record RetroScanStartedEvent(int Total) : AppEvent, IDomainEvent;

internal sealed record RetroFileScannedEvent : AppEvent, IDomainEvent;

internal sealed record RetroCollectionFoundEvent : AppEvent, IDomainEvent;