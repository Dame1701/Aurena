// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Core.Events;

/// <summary>
///     A full set of EQ gains to apply at once (one entry per band, in dB). Raised when a preset or
///     auto-mode swaps the whole curve — both the equaliser controller and the UI sliders react to it,
///     and <see cref="SourceLabel" /> drives the "now-applying" displays (e.g. "Rock + Electronic").
///     Not persisted; see <c>EqualiserSettingsChangedEvent</c> for that.
/// </summary>
public sealed record EqualiserGainsChangedEvent(ImmutableArray<double> Gains, string? SourceLabel)
    : AppEvent, IIntegrationEvent;