// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Published by <c>AudioPlayService</c> to itself when a user skip (next / previous) is requested from
///     outside a bus handler — the transport UI, the remote API and the assistant all call
///     <c>SkipNextTrack()</c> / <c>SkipPreviousTrack()</c> from their own threads. Routing the request
///     through the bus (rather than computing the target index on the caller's thread) puts the read of the
///     current <c>_playingTrack</c>/<c>_playingTrackIndex</c> pair on the service's own serial lane, so it
///     can never observe that pair half-updated by an in-flight advance. See <c>docs/message-bus.md</c>
///     ("dispatch vs fire-and-forget") and the sibling <c>PreloadNextRequestedEvent</c>.
/// </summary>
internal sealed record SkipRequestedEvent(bool Forward) : AppEvent, IDomainEvent;