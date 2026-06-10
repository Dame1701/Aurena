// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

// Reports search-index build progress during startup so the splash can show "Indexing albums X of Y".
// Published per chunk while the index is (re)built; only fires when there is actually work to do.
[MessagePackObject(true)]
public sealed record LibraryIndexingProgressEvent(int Current, int Total) : AppEvent;
