// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     The current logical track changed — fires on a fresh load, a manual skip <b>and</b> a natural
///     end-of-track advance (the play queue draining, a provider picking the next track). Carries the
///     authoritative <see cref="Collection" /> the <see cref="TrackIndex" /> points into, so a consumer
///     resolves the now-current track from one coherent pair rather than caching a collection from the
///     heavier <see cref="MediaEngineTrackChangedEvent" /> (which does <i>not</i> fire on a natural
///     advance) and indexing into it — a correlation that silently resolved against the wrong collection
///     the moment a natural advance crossed collections (an Up Next entry from another album).
///     <para>
///         <see cref="Collection" /> is a deeply immutable <see cref="TrackCollectionSnapshot" />, so this
///         integration event carries no live aggregate. It is null only for the "stopped" signal
///         (<see cref="TrackIndex" /> = -1).
///     </para>
/// </summary>
public sealed record TrackChangedEvent(int TrackIndex, TrackCollectionSnapshot? Collection = null)
    : AppEvent, IIntegrationEvent;