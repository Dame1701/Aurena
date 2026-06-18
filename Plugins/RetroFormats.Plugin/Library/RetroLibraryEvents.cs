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

// A directory the scan turned into a brand-new collection. Carries enough to show the found-list row.
internal sealed record RetroCollectionFoundEvent(
    string Name, string PoolName, string RelativePath) : AppEvent, IDomainEvent;

// A pre-existing collection the scan found genuine changes in (a subsong added, or a name/duration
// changed). Fired at most once per collection per scan; a clean re-scan stays silent.
internal sealed record RetroCollectionUpdatedEvent(
    string Name, string PoolName, string RelativePath) : AppEvent, IDomainEvent;