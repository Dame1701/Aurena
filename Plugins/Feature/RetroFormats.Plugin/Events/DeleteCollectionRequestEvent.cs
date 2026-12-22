// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// A request to remove a collection from the library, and how far that reaches on disk. Domain command —
// published by the grid tile / detail header and consumed only by RetroMediaLibrary (the single retro bus
// subscriber, whose serial lane guards the shared DB + search index). The scope is the user's answer to the
// delete confirmation: OwnedFilesOnly when they chose to spare the folder's other occupants, EntireFolder
// when they did not.
internal sealed record DeleteCollectionRequestEvent(RetroCollectionId Id, FileDeletionScope Scope)
    : AppEvent, IDomainEvent, IAppCommand;