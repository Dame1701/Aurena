// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A remote client (a Subsonic app on a phone) reported a completed play via <c>scrobble</c>. Published
///     by the Subsonic server so the rest of Aurena can treat a phone play like a local one: the kernel
///     records it in play history and, if configured, it is scrobbled onward to ListenBrainz. Carries the
///     track's metadata by value so no consumer has to re-resolve it. Immutable integration event.
/// </summary>
public sealed record RemotePlaybackScrobbledEvent(
    SourceId SourceId,
    TrackId TrackId,
    string TrackName,
    string Artist,
    string? Album,
    TimeSpan Duration,
    DateTime PlayedAtUtc) : AppEvent, IIntegrationEvent;