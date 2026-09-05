// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

// A request to remove an album from the library, and how far that reaches on disk. Domain command — published
// by the grid tile / detail header and consumed only by AlbumMediaLibrary (the single album bus subscriber,
// whose serial lane guards the shared DB + cache). The scope is the user's answer to the delete confirmation:
// OwnedFilesOnly when they chose to spare the folder's other occupants, EntireFolder when they did not.
internal sealed record DeleteAlbumRequestEvent(AlbumId Id, FileDeletionScope Scope)
    : AppEvent, IDomainEvent, IAppCommand;