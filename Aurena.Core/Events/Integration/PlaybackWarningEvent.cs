// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>Why playback is silent, for the transport's warning banner.</summary>
public enum PlaybackWarningKind
{
    /// <summary>Nothing wrong — clears the banner.</summary>
    None,

    /// <summary>
    ///     No engine is registered for the track's type, so it routes to the silent dummy player (e.g. a
    ///     RetroFormats track when that plugin isn't loaded).
    /// </summary>
    NoEngine,

    /// <summary>
    ///     An engine took the track, but GStreamer has no decoder for what is inside it — a format the app
    ///     claims and this install cannot decode, which is a packaging problem rather than a broken file.
    /// </summary>
    MissingDecoder,

    /// <summary>
    ///     The file could not be played for some other reason — truncated, corrupt, or not the kind of file
    ///     its name claims. Distinct from <see cref="MissingDecoder" /> because nothing about the install
    ///     needs fixing: this one file is the problem.
    /// </summary>
    Failed,

    /// <summary>
    ///     The library still lists the track but its file is no longer where it was imported from — moved,
    ///     renamed, deleted, or on a drive that isn't mounted. Nothing was ever opened, so there is no
    ///     decoding failure to report; without this the track simply refuses to start.
    /// </summary>
    FileMissing
}

/// <summary>
///     Why the track now playing is silent, or <see cref="PlaybackWarningKind.None" /> when it isn't. The
///     transport mirrors this directly: it shows a warning while a reason stands and clears it the moment a
///     real engine plays (or playback stops), so nothing has to be cleared by hand.
///     <para>
///         <see cref="Detail" /> is the reason's subject, and its meaning follows the kind:
///         <see cref="PlaybackWarningKind.NoEngine" /> carries the lower-cased file extension without a dot
///         ("sid"), <see cref="PlaybackWarningKind.MissingDecoder" /> carries GStreamer's own description of
///         what is absent ("Wavpack decoder"). Empty for <see cref="PlaybackWarningKind.None" />.
///     </para>
///     <para>
///         Deliberately one event with a kind rather than one event per reason: the banner holds a single
///         piece of state, and two events racing to set and clear it is how a stale warning survives a track
///         that plays perfectly well.
///     </para>
/// </summary>
public sealed record PlaybackWarningEvent(PlaybackWarningKind Kind, string Detail) : AppEvent, IIntegrationEvent;
