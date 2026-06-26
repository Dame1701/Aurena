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
        AccentColourService.ApplyAccentColor(Application.Current!, accent);
    }

    public void RevertToSystemAccent()
    {
        // Apply the platform accent when one is readable (KDE), otherwise fall back to the
        // default accent — either way an explicit colour is applied, so switching back to
        // "system" from a custom accent takes effect immediately rather than no-op'ing.
        var accent = AccentColourService.TryReadKdeAccentColor() ?? AccentColourService.DefaultAccent;
        AccentColourService.ApplyAccentColor(Application.Current!, accent);
    }

    public Color? TryReadSystemAccent()
        => AccentColourService.TryReadKdeAccentColor();
}