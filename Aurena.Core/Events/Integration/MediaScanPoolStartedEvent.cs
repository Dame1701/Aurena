// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     Published by the scan coordinator as it begins walking each media pool in turn. The walk is
///     pool-sequential, so at most one pool is "started but not yet finished" at a time — the Scan hub
///     uses this to show which pool is currently being scanned (a breathing tab title). The hub clears
///     that marker when the scan ends, whether it completed or was cancelled.
/// </summary>
public sealed record MediaScanPoolStartedEvent(MediaPoolId PoolId) : AppEvent, IIntegrationEvent;