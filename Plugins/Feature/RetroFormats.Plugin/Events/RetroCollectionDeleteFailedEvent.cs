// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Events;

// The collection left the library, but deleting its files from disk failed. Domain event — the library view
// surfaces the message. Consumed only within this assembly.
internal sealed record RetroCollectionDeleteFailedEvent(RetroCollectionId Id, string Message)
    : AppEvent, IDomainEvent;