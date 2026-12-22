// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     Wraps a discrete appearance change (skin, light/dark, accent mode) in a quick fade-out/fade-in so the
///     new look cross-fades in rather than snapping. The change itself is synchronous (an in-place brush
///     mutation), so <paramref name="apply" /> runs at the trough while the UI is invisible.
/// </summary>
public interface IThemeTransitionService
{
    /// <summary>
    ///     Fades the UI out, invokes <paramref name="apply" /> while it is invisible, then fades it back in.
    ///     Falls back to applying inline (no fade) when no window is available, off the UI thread, or when a
    ///     transition is already running — so the applied state is always correct even without the animation.
    /// </summary>
    void Run(Action apply);
}