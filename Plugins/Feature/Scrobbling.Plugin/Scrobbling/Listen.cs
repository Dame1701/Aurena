// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     One scrobbleable play: the minimum a listen service needs, captured at the moment the track
///     became eligible. Immutable — it is produced by the eligibility tracker, parked in the durable
///     queue, and later handed to <see cref="IScrobbler" />; nothing mutates it in between.
///     <para>
///         <see cref="ListenedAtUtc" /> is the moment the track <i>started</i> (not when it was submitted),
///         so a listen queued while offline still lands in the user's history at the correct time once it
///         finally goes up.
///     </para>
/// </summary>
internal sealed record Listen(
    string TrackName,
    string ArtistName,
    string? ReleaseName,
    TimeSpan Duration,
    DateTime ListenedAtUtc);