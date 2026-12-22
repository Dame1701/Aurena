// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     Distributes the collection to <i>play</i> (and the index within it) to the audio service, the
///     auto-equaliser, the SSE relay and the play-history recorder. A collection-distribution / play
///     event, not a pure notification: the audio service loads and plays from the snapshot's tracks, and
///     the auto-equaliser reads its genres.
///     <para>
///         The payload is a <see cref="TrackCollectionSnapshot" /> — a deeply immutable freeze of the
///         playing collection — so this carries no live aggregate and needs no exception to the
///         integration-event immutability rule. Publish it via
///         <see cref="MessageBus.PlaybackPublishExtensions.PublishTrackChange" />, which performs the freeze.
///     </para>
/// </summary>
public sealed record MediaEngineTrackChangedEvent(TrackCollectionSnapshot TrackCollection, int NewTrackIndex)
    : AppEvent, IIntegrationEvent;