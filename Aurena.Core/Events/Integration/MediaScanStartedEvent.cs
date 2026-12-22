// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Published once by the scan coordinator when a library scan begins, carrying the aggregate
///     number of files it will process across every contributing source. Drives the hub's single
///     progress bar.
/// </summary>
public sealed record MediaScanStartedEvent(int Total) : AppEvent, IIntegrationEvent;