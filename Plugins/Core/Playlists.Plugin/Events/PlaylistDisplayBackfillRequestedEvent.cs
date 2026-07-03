// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Playlists.Plugin.Events;

// Published by PlaylistMediaLibrary to itself at StartAsync to run the one-time display-column backfill
// on its own serial queue, alongside the save/remove/reload handlers. Those handlers and the backfill
// both read-modify-write the same playlist rows, so the backfill must ride the lane rather than run
// fire-and-forget (a `_ = Task.Run(...)` could commit concurrently with a handler and lose the bus's
// serialization guard). Mirrors AudioPlayService's PreloadNextRequestedEvent. See docs/message-bus.md.
internal sealed record PlaylistDisplayBackfillRequestedEvent : AppEvent, IDomainEvent;
