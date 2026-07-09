// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Media;

namespace Aurena.UI.Editors;

/// <summary>
///     Loads user skin packs and applies their appearance (palette colours, bundled fonts, transport
///     position) live, mirroring <see cref="IAccentColourService" />. "Default" (or null) means the
///     built-in appearance with no skin layered on top.
/// </summary>
public interface ISkinService
{
    /// <summary>Skin display names for the picker, always led by "Default".</summary>
    IReadOnlyList<string> AvailableSkins { get; }

    /// <summary>The applied skin's name, or null when the built-in default is active.</summary>
    string? ActiveSkinName { get; }

    /// <summary>True when the active skin docks the transport to the top instead of the bottom.</summary>
    bool TransportAtTop { get; }

    /// <summary>The active skin's accent colour, or null when it supplies none — the source for "Skin" accent mode.</summary>
    Color? SkinAccent { get; }

    /// <summary>Raised after a skin is applied, so layout-dependent consumers can refresh.</summary>
    event EventHandler? SkinChanged;

    /// <summary>Applies the named skin live; null or "Default" restores the built-in appearance.</summary>
    void Apply(string? skinName);

    /// <summary>
    ///     Re-applies the active skin's colour overrides on top of a freshly-set accent, so overrides
    ///     written as the literal "accent" track the live accent colour. Called after every accent change.
    /// </summary>
    void ReapplyOverlay(Color accent);

    /// <summary>Re-scans the skins folder so newly added files appear in <see cref="AvailableSkins" />.</summary>
    void RefreshAvailableSkins();
}
