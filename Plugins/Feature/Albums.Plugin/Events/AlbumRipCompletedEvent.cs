// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

// Published by AlbumFinaliseNode once a producing workflow's audio has landed; the album library
// reconciles, indexes and fetches artwork for the folder. Publisher and subscriber both live in this
// plugin, so it is a domain event.
internal sealed record AlbumRipCompletedEvent(string OutputDirectory, MediaPoolId PoolId) : AppEvent, IDomainEvent;
