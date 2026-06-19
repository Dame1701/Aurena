// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Published once by the scan coordinator when a library scan begins, carrying the aggregate
///     number of files it will process across every contributing source. Drives the hub's single
///     progress bar.
/// </summary>
public sealed record MediaScanStartedEvent(int Total) : AppEvent, IIntegrationEvent;
