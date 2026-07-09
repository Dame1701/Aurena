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

    public SkinColours? Colours { get; set; }

    public SkinFonts? Fonts { get; set; }

    public SkinLayout? Layout { get; set; }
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