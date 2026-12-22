// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// A collection has left the library. Domain event — the grid drops its tile and the open detail view (if it
// is this collection) navigates back. Consumed only within this assembly.
internal sealed record RetroCollectionRemovedEvent(RetroCollectionId Id) : AppEvent, IDomainEvent;