// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     The loudness gain now in force on the playback chain, published whenever it is (re)computed — a track
///     change, or a live settings edit. Lets the transport show what normalisation is actually doing to the
///     playing track without reaching into the coordinator that decided it.
///     <para>
///         <paramref name="IsNormalising" /> is not derivable from the gain: 0 dB is both "normalisation is
///         off" and a perfectly ordinary measured result, and only the first should read as "not doing
///         anything". <paramref name="Origin" /> is null when the track carries no measurement at all, so
///         the gain is the configured fallback rather than anything measured from this track.
///     </para>
/// </summary>
public sealed record LoudnessGainAppliedEvent(
    TrackId TrackId,
    bool IsNormalising,
    double GainDb,
    LoudnessOrigin? Origin) : AppEvent, IIntegrationEvent;
