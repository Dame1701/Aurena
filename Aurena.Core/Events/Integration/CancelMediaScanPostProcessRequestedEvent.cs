// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Asks whatever owns the current post-scan finalisation phase (e.g. the album artwork sweep) to
///     cancel it. Published by the Scan hub's shared cancel button so one control stops both the media
///     walk and the finalising phase; the owning plugin cancels its own work. A command — the plugin
///     running the phase is its one intended owner.
/// </summary>
public sealed record CancelMediaScanPostProcessRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;
