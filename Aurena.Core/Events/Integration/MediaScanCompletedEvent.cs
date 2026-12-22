// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

/// <summary>
///     Published when the library scan node finishes its walk, carrying the problems it hit (per directory /
///     consumer), empty on a clean run. It is the hub's error channel: now the scan runs inside a workflow the
///     hub submits rather than a coordinator call it awaits, the aggregated errors the walk used to return can
///     no longer come back through the call — they ride this event to the Scan tab's banner instead.
/// </summary>
public sealed record MediaScanCompletedEvent(ImmutableArray<string> Errors) : AppEvent, IIntegrationEvent;