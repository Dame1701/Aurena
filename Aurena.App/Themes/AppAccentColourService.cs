// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Editors;
using Avalonia;
using Avalonia.Media;

namespace Aurena.Themes;

/// <summary>
///     DI-registered implementation of <see cref="IAccentColourService" /> that
///     delegates to the static <see cref="AccentColourService" /> helpers.
/// </summary>
public class AppAccentColourService : IAccentColourService
{
    public void ApplyAccent(Color accent)
    {
        AccentColourService.ApplyAccentColour(Application.Current!, accent);
    }

    public Color? TryReadSystemAccent()
        => AccentColourService.TryReadKdeAccentColour();
}