// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record MediaLibraryScanItemsEvent(MediaLibraryId Id, string Path) : AppEvent;