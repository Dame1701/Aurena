// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Announced when a seek is requested on <see cref="Aurena.Core.IAudioPlayService" />, carrying the
///     target as a percentage (0–100) of the track's full, real duration — the same canonical space as
///     <see cref="MediaEngineTrackPositionChangedEvent" />. Lets every UI (desktop transport, Remote
///     Web, …) move and hold its position bar at the new target the instant the seek is requested,
///     regardless of which client requested it, rather than each client updating only its own bar.
/// </summary>
public sealed record MediaEngineSeekRequestedEvent(float Position) : AppEvent, IIntegrationEvent;