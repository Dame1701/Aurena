// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Events;
using Aurena.Extensibility;

namespace RetroFormats.Plugin.Events;

// The grid's badge-facet selection changed. The open track list caches it so a filtered tile opens showing only
// the matching subsongs, and re-narrows in place when the selection changes while a collection is open. Domain
// event — carried between the grid and detail view models within this assembly; MediaBadge is deeply immutable.
internal sealed record RetroCollectionFilterChangedEvent(
    ImmutableArray<MediaBadge> Selected) : AppEvent, IDomainEvent
{
    public BadgeFilter ToFilter()
        => Selected.IsDefaultOrEmpty
            ? BadgeFilter.Empty
            : new BadgeFilter
            {
                Selected = Selected
            };
}