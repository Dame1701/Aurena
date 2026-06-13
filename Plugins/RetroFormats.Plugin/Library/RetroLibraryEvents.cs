// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Library;

internal sealed record RetroLibraryLoadedEvent : AppEvent;

internal sealed record RetroLibraryScanCompletedEvent(bool IsScanning) : AppEvent;

internal sealed record RetroCollectionSelectedEvent(RetroCollectionId CollectionId) : AppEvent;

internal sealed record RetroScanStartedEvent(int Total) : AppEvent;

internal sealed record RetroFileScannedEvent : AppEvent;

internal sealed record RetroCollectionFoundEvent : AppEvent;