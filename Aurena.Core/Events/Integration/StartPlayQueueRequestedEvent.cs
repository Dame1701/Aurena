// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Requests playback start from the head of the "Up Next" queue when nothing is currently playing — the
///     transport's Play button raises this so a queue restored on relaunch (with no current track) can be
///     started. A no-op when something is already playing or the queue is empty. A command applied on the
///     audio service's serial lane, which owns the queue.
/// </summary>
public sealed record StartPlayQueueRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;