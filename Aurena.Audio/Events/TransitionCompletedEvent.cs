// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Audio.Events;

/// <summary>
///     Published when a track transition has fully completed and the outgoing pipeline has
///     been torn down. AudioPlayService listens to this to pre-load the following track now
///     that the next-track slot is free.
/// </summary>
internal sealed record TransitionCompletedEvent : AppEvent, IDomainEvent;