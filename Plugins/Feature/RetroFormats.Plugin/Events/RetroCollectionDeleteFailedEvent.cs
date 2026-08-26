// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// The collection left the library, but deleting its files from disk failed. Domain event — the library view
// surfaces the message. Consumed only within this assembly.
internal sealed record RetroCollectionDeleteFailedEvent(RetroCollectionId Id, string Message)
    : AppEvent, IDomainEvent;
