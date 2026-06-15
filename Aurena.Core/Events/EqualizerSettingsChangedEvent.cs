// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using MessagePack;

namespace Aurena.Core.Events;

/// <summary>
///     Persisted EQ state — written to the "Equalizer" settings section. Distinct from the
///     transient <see cref="EqualizerGainsChangedEvent" /> used to apply a curve at runtime.
/// </summary>
[MessagePackObject(true)]
public sealed record EqualizerSettingsChangedEvent(
    EqualizerMode Mode,
    GenreBlendStrategy AutoStrategy,
    string? SelectedPresetName,
    double[] ManualGains) : AppEvent;