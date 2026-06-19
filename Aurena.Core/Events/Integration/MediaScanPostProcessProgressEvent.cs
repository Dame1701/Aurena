// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Progress of a post-scan finalisation phase (e.g. the album artwork sweep that runs once the
///     library scan completes). Published generically so the central scan hub can show the phase
///     without depending on the plugin internals that perform it; <see cref="Complete" /> marks the
///     phase finished.
/// </summary>
public sealed record MediaScanPostProcessProgressEvent(
    string Label,
    int Current,
    int Total,
    bool Complete) : AppEvent, IIntegrationEvent;
