// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     Announces that a media pool's reachability changed — chiefly that a network pool the mounter just
///     brought online (or that dropped offline) has a new status. A pool coming back
///     <see cref="PoolReachability.Online" />
///     lets a subscriber fire the scan that was deferred while it was unreachable. A notification, not a
///     command: it states what already happened.
/// </summary>
public sealed record MediaPoolReachabilityChangedEvent(MediaPoolId PoolId, PoolReachability Reachability)
    : AppEvent, IIntegrationEvent;