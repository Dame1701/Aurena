// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// A collection has left the library. Domain event — the grid drops its tile and the open detail view (if it
// is this collection) navigates back. Consumed only within this assembly.
internal sealed record RetroCollectionRemovedEvent(RetroCollectionId Id) : AppEvent, IDomainEvent;
