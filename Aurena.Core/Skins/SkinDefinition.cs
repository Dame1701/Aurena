// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Skins;

/// <summary>
///     The on-disk shape of a user skin (<c>.skin</c> JSON). Pure data: parsing the hex colours,
///     resolving the fonts and applying everything live is the host's skin service. Every section
///     is optional — a missing section means "keep the app defaults".
/// </summary>
public sealed class SkinDefinition
{
    /// <summary>Display name shown in the Appearance picker.</summary>
    public string? Name { get; set; }

    /// <summary>Format version, so the schema can evolve without misreading old files.</summary>
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Skin-supplied accent colour in #RRGGBB. Parsed now; applied in a later phase.</summary>
    public string? Accent { get; set; }

    /// <summary>
    ///     The theme variants this skin is designed for — any of "light" / "dark". Null or empty means both.
    ///     A skin listing only one disables the other mode button (and the System auto-switch) and forces that
    ///     mode when the skin is applied.
    /// </summary>
    public string[]? Modes { get; set; }

    public SkinColours? Colours { get; set; }

    public SkinFonts? Fonts { get; set; }

    public SkinSurfaces? Surfaces { get; set; }

    public SkinLayout? Layout { get; set; }
}

/// <summary>
///     Optional per-surface treatments layered over the theme colours. Each surface maps to one of the
///     named background brushes; an <see cref="SkinSurface.Image" /> paints a (optionally tiled) texture,
///     while <see cref="SkinSurface.Opacity" /> below 1 makes the fill translucent so a surface behind it
///     (e.g. a tiled window backdrop) shows through.
/// </summary>
public sealed class SkinSurfaces
{
    /// <summary>The outermost window backdrop (AurenaWindowBackgroundBrush).</summary>
    public SkinSurface? Window { get; set; }

    /// <summary>
    ///     Shorthand for every panel surface at once — the general panel brush plus all three shell frames.
    ///     <see cref="Editor" /> / <see cref="Tabs" /> / <see cref="Transport" /> override an individual frame.
    /// </summary>
    public SkinSurface? Panel { get; set; }

    /// <summary>The editor panel frame (AurenaEditorBackgroundBrush).</summary>
    public SkinSurface? Editor { get; set; }

    /// <summary>The main media-tab frame (AurenaTabsBackgroundBrush).</summary>
    public SkinSurface? Tabs { get; set; }

    /// <summary>The player transport frame (AurenaTransportBackgroundBrush).</summary>
    public SkinSurface? Transport { get; set; }

    /// <summary>The section-panel cards (IconBarBackgroundBrush).</summary>
    public SkinSurface? Card { get; set; }
}

public sealed class SkinSurface
{
    /// <summary>
    ///     Skin-relative path to a background image (PNG/JPG), shared by both theme variants unless
    ///     <see cref="ImageLight" /> / <see cref="ImageDark" /> override it. Null leaves the fill a solid colour.
    /// </summary>
    public string? Image { get; set; }

    /// <summary>Light-variant background image; falls back to <see cref="Image" /> when unset.</summary>
    public string? ImageLight { get; set; }

    /// <summary>Dark-variant background image; falls back to <see cref="Image" /> when unset.</summary>
    public string? ImageDark { get; set; }

    /// <summary>When an image is set, repeat it at native size instead of stretching to fill.</summary>
    public bool Tile { get; set; }

    /// <summary>Fill opacity 0..1; below 1 reveals whatever is painted behind the surface.</summary>
    public double Opacity { get; set; } = 1.0;
}

public sealed class SkinColours
{
    /// <summary>Palette-key → #RRGGBB(AA) overrides applied in the light theme variant.</summary>
    public Dictionary<string, string>? Light { get; set; }

    /// <summary>Palette-key → #RRGGBB(AA) overrides applied in the dark theme variant.</summary>
    public Dictionary<string, string>? Dark { get; set; }
}

public sealed class SkinFonts
{
    /// <summary>Bundled family for the app UI face (e.g. "Inter").</summary>
    public string? Default { get; set; }

    /// <summary>Bundled family for the monospace face.</summary>
    public string? Mono { get; set; }

    /// <summary>Accessibility-zoom multiplier over the type + height scale. Parsed now; applied in a later phase.</summary>
    public double UiScale { get; set; } = 1.0;
}

public sealed class SkinLayout
{
    /// <summary>"top" or "bottom"; anything else falls back to the default (bottom).</summary>
    public string? TransportPosition { get; set; }

    /// <summary>"left" or "right"; parsed now, applied in a later phase.</summary>
    public string? EditorSide { get; set; }
}