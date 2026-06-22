// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

/// <summary>
///     Published by the routing engine whenever the active engine changes, reporting whether playback
///     fell back to the silent dummy player because no engine is registered for the track's type (e.g.
///     a RetroFormats track when that plugin isn't loaded). The transport mirrors this directly: it
///     shows the warning while <see cref="IsFallback" /> is true and clears it the moment a real engine
///     takes over (or playback stops). <see cref="TrackType" /> is the (lower-cased) file extension
///     without the leading dot, e.g. "sid"; it is empty when <see cref="IsFallback" /> is false.
/// </summary>
public sealed record DummyPlaybackChangedEvent(bool IsFallback, string TrackType) : AppEvent, IIntegrationEvent;
