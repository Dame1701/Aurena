// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Published by <c>AudioPlayService</c> to itself when a stop is requested from outside a bus handler —
///     the jukebox and the album save/rename workflows all call <c>Stop()</c> from their own threads.
///     Routing the request through the bus puts the clearing of the <c>_playingTrack</c>/
///     <c>_playingTrackIndex</c>/<c>PlayingTrackCollection</c> trio on the service's own serial lane, so it
///     can never interleave with the advance handlers that write the same trio. See <c>docs/message-bus.md</c>
///     ("dispatch vs fire-and-forget") and the sibling <c>PreloadNextRequestedEvent</c>.
/// </summary>
internal sealed record StopRequestedEvent : AppEvent, IDomainEvent;