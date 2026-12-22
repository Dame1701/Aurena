// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Published by the media engine when the current stream ends and there is no prerolled
///     next track to transition to. AudioPlayService decides what to do (repeat the track or
///     stop) — the engine itself stays ignorant of play modes and queues.
/// </summary>
internal sealed record PlaybackEndedEvent : AppEvent, IDomainEvent;