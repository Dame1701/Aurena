// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

/// <summary>
///     The genres of an already-loaded track collection changed — e.g. a MusicBrainz scan aggregated and
///     persisted genre tags on save. Carries the new genres so auto-mode EQ can re-resolve its curve when
///     this names the collection it is tracking, sparing the user from closing and reopening the album to
///     pick up the new genres. Carrying the values (rather than an id to re-read off a held collection)
///     keeps the auto-EQ coordinator free of any live aggregate reference.
/// </summary>
public sealed record PlayingCollectionGenresChangedEvent(Guid CollectionId, ImmutableArray<string> Genres)
    : AppEvent, IIntegrationEvent;