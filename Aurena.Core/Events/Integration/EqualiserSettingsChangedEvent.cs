// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Core.Configuration;

namespace Aurena.Core.Events;

/// <summary>
///     Persisted EQ state — written to the "Equalizer" settings section. Distinct from the
///     transient <see cref="EqualiserGainsChangedEvent" /> used to apply a curve at runtime.
/// </summary>
public sealed record EqualiserSettingsChangedEvent(
    bool Bypassed,
    EqualiserMode Mode,
    GenreBlendStrategy AutoStrategy,
    ImmutableArray<string> SelectedPresetNames,
    ImmutableArray<double> ManualGains) : AppEvent, IIntegrationEvent;