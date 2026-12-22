// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

// The width of one bar in the transport's VU meter changed. Persisted into the shared "Theme" settings
// section under its own key, independent of the other Theme events so it never rewrites them. Narrower
// bars mean more of them: the meter derives its count from its own width, so the count also grows with
// the window. Null restores the built-in default. Applied live — the transport rebinds and repaints.
public sealed record VuBarPitchChangedEvent(
    double? VuBarPitch) : AppEvent, IIntegrationEvent;
