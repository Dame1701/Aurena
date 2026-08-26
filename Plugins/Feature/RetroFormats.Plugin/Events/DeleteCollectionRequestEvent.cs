// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// A request to remove a collection from the library, optionally deleting its files from disk. Domain command —
// published by the grid tile / detail header and consumed only by RetroMediaLibrary (the single retro bus
// subscriber, whose serial lane guards the shared DB + search index).
internal sealed record DeleteCollectionRequestEvent(RetroCollectionId Id, bool DeleteFiles)
    : AppEvent, IDomainEvent, IAppCommand;
