// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Configuration;

namespace Aurena.Core.Events;

/// <summary>
///     Persisted EQ state — written to the "Equalizer" settings section. Distinct from the
///     transient <see cref="EqualizerGainsChangedEvent" /> used to apply a curve at runtime.
/// </summary>
public sealed record EqualizerSettingsChangedEvent(
    bool Bypassed,
    EqualizerMode Mode,
    GenreBlendStrategy AutoStrategy,
    ImmutableArray<string> SelectedPresetNames,
    ImmutableArray<double> ManualGains) : AppEvent, IIntegrationEvent;