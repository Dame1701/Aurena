// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

// Announced after a media pool is deleted, carrying the id that is now gone so each library slice can
// hard-cascade its own pool-scoped content out of the database (its tracks/collections and their search
// index). Integration: concrete subscribers live in other assemblies (Albums, Retro). Distinct from the
// general MediaPoolsChangedEvent, which only says "the pool set changed" and carries no id.
public sealed record MediaPoolRemovedEvent(MediaPoolId PoolId) : AppEvent, IIntegrationEvent;