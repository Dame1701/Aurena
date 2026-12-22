// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     Published by a contributed post-scan step (the album artwork sweep) as it begins working on each media
///     pool in turn, so the Scan hub can breathe that step's per-pool toggle — the post-scan analogue of
///     <see cref="MediaScanPoolStartedEvent" /> for the file walk. <see cref="StepId" /> is the contributor's
///     stable step id, matching the descriptor the hub rendered the toggle from, so the hub routes the pulse to
///     the right toggle without naming the feature. The hub clears the pulse when the scan ends.
/// </summary>
public sealed record PostScanStepPoolStartedEvent(string StepId, MediaPoolId PoolId) : AppEvent, IIntegrationEvent;