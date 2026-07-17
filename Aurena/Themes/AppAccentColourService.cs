// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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