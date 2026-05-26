// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;
using MessagePack;

namespace Album.Plugin.Events;

[MessagePackObject(true)]
public sealed record MediaLibrarySearchItemsEvent(MediaLibraryId Id, string SearchTerms) : AppEvent;
