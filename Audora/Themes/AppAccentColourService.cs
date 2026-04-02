// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Editors;
using Avalonia;
using Avalonia.Media;

namespace Audora.Themes;

/// <summary>
///     DI-registered implementation of <see cref="IAccentColourService" /> that
///     delegates to the static <see cref="AccentColourService" /> helpers.
/// </summary>
public class AppAccentColourService : IAccentColourService
{
    public void ApplyAccent(Color accent)
    {
        AccentColourService.ApplyAccentColor(Application.Current!, accent);
    }

    public void RevertToSystemAccent()
    {
        AccentColourService.TryApplyPlatformAccent(Application.Current!);
    }

    public Color? TryReadSystemAccent()
    {
        return AccentColourService.TryReadKdeAccentColor();
    }
}