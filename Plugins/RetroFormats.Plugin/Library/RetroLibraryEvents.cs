// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace RetroFormats.Plugin.Library;

internal sealed record RetroLibraryLoadedEvent : AppEvent, IDomainEvent;

internal sealed record RetroLibraryScanCompletedEvent(bool IsScanning) : AppEvent, IDomainEvent;


internal sealed record RetroScanStartedEvent(int Total) : AppEvent, IDomainEvent;

internal sealed record RetroFileScannedEvent : AppEvent, IDomainEvent;

internal sealed record RetroCollectionFoundEvent : AppEvent, IDomainEvent;