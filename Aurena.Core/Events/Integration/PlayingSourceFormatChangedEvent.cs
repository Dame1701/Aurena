// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     What the engine that just loaded <paramref name="TrackId" /> is decoding or synthesising, so the
///     transport can show the source end of the signal chain. A null <paramref name="Source" /> means the
///     engine could not tell (an unreadable or unreachable file) — a positive statement about this track,
///     not silence.
///     <para>
///         Contributed, not required: an engine that publishes nothing simply leaves the source end of the
///         readout blank, exactly as a plugin's absence removes a capability rather than breaking one.
///     </para>
///     <para>
///         The track id is carried rather than implied because a source can be reported asynchronously (a
///         file probe runs off the load path), and a skip can land a probe's answer after the next track has
///         already started. The consumer matches on the id instead of trusting arrival order.
///     </para>
/// </summary>
public sealed record PlayingSourceFormatChangedEvent(TrackId TrackId, AudioSourceFormat? Source)
    : AppEvent, IIntegrationEvent;
