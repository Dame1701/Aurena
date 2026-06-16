// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     Distributes the collection to <i>play</i> (and the index within it) to the audio service, the
///     auto-equaliser, the SSE relay and the play-history recorder. It is a collection-distribution /
///     play event, not a pure notification: the audio service loads and plays from
///     <see cref="TrackCollection" />'s tracks, and the auto-equaliser reads its genre capability — so
///     the live aggregate must travel with the event and cannot be flattened to an identity DTO.
///     <para>
///         <b>Documented exception to the integration-event immutability rule.</b>
///         <see cref="TrackCollection" /> is a mutable aggregate. Handlers must treat it as read-only.
///         Making this fully immutable needs a command/notification split (a play-command carrying the
///         collection, separate from a thin "track changed" notification) — deferred, not in scope here.
///     </para>
/// </summary>
public sealed record MediaEngineTrackChangedEvent(TrackCollection TrackCollection, int NewTrackIndex) : AppEvent, IIntegrationEvent;