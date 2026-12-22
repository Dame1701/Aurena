// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     One tick per file the scan coordinator has processed. The hub counts these against the total
///     reported by <see cref="MediaScanStartedEvent" />.
/// </summary>
public sealed record MediaScanProgressEvent : AppEvent, IIntegrationEvent;