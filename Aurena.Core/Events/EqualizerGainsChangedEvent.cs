// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

/// <summary>
///     A full set of EQ gains to apply at once (one entry per band, in dB). Raised when a preset or
///     auto-mode swaps the whole curve — both the equaliser controller and the UI sliders react to it,
///     and <see cref="SourceLabel" /> drives the "now-applying" displays (e.g. "Rock + Electronic").
///     Not persisted; see <c>EqualizerSettingsChangedEvent</c> for that.
/// </summary>
[MessagePackObject(true)]
public sealed record EqualizerGainsChangedEvent(double[] Gains, string? SourceLabel) : AppEvent;
