// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;
using MessagePack;

namespace RetroFormats.Plugin.Library;

[MessagePackObject(true)]
public sealed record RetroLibraryLoadedEvent : AppEvent;

[MessagePackObject(true)]
public sealed record RetroLibraryScanCompletedEvent(bool IsScanning) : AppEvent;

[MessagePackObject(true)]
public sealed record RetroCollectionSelectedEvent(RetroCollectionId CollectionId) : AppEvent;

[MessagePackObject(true)]
public sealed record RetroScanStartedEvent(int Total) : AppEvent;

[MessagePackObject(true)]
public sealed record RetroFileScannedEvent : AppEvent;

[MessagePackObject(true)]
public sealed record RetroCollectionFoundEvent : AppEvent;