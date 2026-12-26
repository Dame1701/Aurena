// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using System.Text.Json.Serialization;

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

    public SkinSurfaces? Surfaces { get; set; }

    public SkinLayout? Layout { get; set; }

    public SkinBorder? Border { get; set; }

    /// <summary>
    ///     Opacity the album/podcast/module grid artwork is drawn at, 0..1 (matching the surface
    ///     <c>opacity</c> convention): 1 (or unset) paints it fully opaque, 0 makes it fully transparent.
    ///     Applied to every media grid tile's artwork; the rest of the tile (caption, backing) is unaffected.
    /// </summary>
    public double? GridArtworkOpacity { get; set; }
}

/// <summary>
///     A vector frame border for the shell's panels, drawn by <c>OrnamentFrame</c>. A skin authors just the
///     top-left corner (in a <see cref="CornerSize" /> box) and, optionally, a centre motif for the straight
///     edges; the control mirrors the corner to all four and flexes the edges around the motif. Every field is
///     optional — a missing one keeps the control's plain rounded-rectangle default. Paths are SVG path data.
/// </summary>
public sealed class SkinBorder
{
    /// <summary>Top-left corner outline, from (CornerSize,0) on the top edge to (0,CornerSize) on the left.</summary>
    public string? Corner { get; set; }

    /// <summary>Side of the square box the corner path is authored in.</summary>
    public double? CornerSize { get; set; }

    /// <summary>Centre motif for each edge, authored along the top edge from (-EdgeSize/2,0) to (EdgeSize/2,0).</summary>
    public string? Edge { get; set; }

    /// <summary>Extent the edge motif occupies along an edge (the gap the straight run leaves for it).</summary>
    public double? EdgeSize { get; set; }

    /// <summary>Inset in px of a concentric inner border (a "double line"); 0/absent = a single line.</summary>
    public double? Gap { get; set; }

    /// <summary>A per-corner accent (e.g. a screw / rivet), authored in the corner box, drawn once per corner.</summary>
    public string? Accent { get; set; }

    /// <summary>Content inset inside the border, so the panel's content clears the ornament.</summary>
    public double? Padding { get; set; }
}

/// <summary>
///     Optional per-surface treatments layered over the theme colours. Each surface maps to one of the
///     named background brushes; a <see cref="SkinSurface.Colour" /> repaints the fill and an
///     <see cref="SkinSurface.Image" /> paints a (optionally tiled) texture — set both and the colour is
///     painted behind the image. <see cref="SkinSurface.Opacity" /> below 1 fades the fill (or the image
///     toward the colour behind it), so whatever sits behind — the surface's own colour, else a tiled
///     window backdrop — shows through.
/// </summary>
public sealed class SkinSurfaces
{
    /// <summary>The outermost window backdrop (MainWindowBackgroundBrush).</summary>
    public SkinSurface? Window { get; set; }

    /// <summary>
    ///     Shorthand for every panel surface at once — the general panel brush plus all three shell frames.
    ///     <see cref="Editor" /> / <see cref="Tabs" /> / <see cref="Transport" /> override an individual frame.
    /// </summary>
    public SkinSurface? Panel { get; set; }

    /// <summary>The editor panel frame (MainWindowEditorBackgroundBrush).</summary>
    public SkinSurface? Editor { get; set; }

    /// <summary>The main media-tab frame (MainWindowTabAreaBackgroundBrush).</summary>
    public SkinSurface? Tabs { get; set; }

    /// <summary>The player transport frame (MainWindowTransportBackgroundBrush).</summary>
    public SkinSurface? Transport { get; set; }

    /// <summary>The section-panel cards (SectionPanelBackgroundBrush).</summary>
    public SkinSurface? Card { get; set; }
}

public sealed class SkinSurface
{
    /// <summary>
    ///     Solid fill colour for this surface, per theme variant — a shorthand for setting the surface's
    ///     background brush in <c>colours</c>. Null (or a null variant within it) keeps the theme's own fill.
    ///     When an <see cref="Image" /> is also set for that variant, the colour is painted behind the image,
    ///     so a semi-transparent texture (or an <see cref="Opacity" /> below 1) reveals it instead of the
    ///     window backdrop.
    /// </summary>
    public SkinSurfaceColour? Colour { get; set; }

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

    /// <summary>
    ///     Fill opacity 0..1 per theme variant; below 1 reveals whatever is behind the surface — its own
    ///     <see cref="Colour" /> when one is set beneath an image, otherwise the surface painted behind it.
    ///     Null (or a variant left out) is fully opaque.
    /// </summary>
    public SkinSurfaceOpacity? Opacity { get; set; }
}

/// <summary>
///     A surface opacity per theme variant, written <c>{ "light": 0.3, "dark": 0.5 }</c>. A plain number sets
///     both variants, so skins written before opacity was per variant still load.
/// </summary>
[JsonConverter(typeof(SkinSurfaceOpacityConverter))]
public sealed class SkinSurfaceOpacity
{
    /// <summary>Light-variant opacity; null is fully opaque.</summary>
    public double? Light { get; set; }

    /// <summary>Dark-variant opacity; null is fully opaque.</summary>
    public double? Dark { get; set; }
}

// Reads either form of surface opacity: a number (both variants) or a { light, dark } object.
internal sealed class SkinSurfaceOpacityConverter : JsonConverter<SkinSurfaceOpacity>
{
    public override SkinSurfaceOpacity Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            var both = reader.GetDouble();
            return new SkinSurfaceOpacity { Light = both, Dark = both };
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("A surface opacity must be a number or an object with light and dark numbers.");
        }

        var opacity = new SkinSurfaceOpacity();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString();
            reader.Read();
            double? value = reader.TokenType == JsonTokenType.Null ? null : reader.GetDouble();
            if (string.Equals(name, "light", StringComparison.OrdinalIgnoreCase))
            {
                opacity.Light = value;
            }
            else if (string.Equals(name, "dark", StringComparison.OrdinalIgnoreCase))
            {
                opacity.Dark = value;
            }
            else
            {
                reader.Skip();
            }
        }

        return opacity;
    }

    public override void Write(Utf8JsonWriter writer, SkinSurfaceOpacity value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        if (value.Light is { } light)
        {
            writer.WriteNumber("light", light);
        }

        if (value.Dark is { } dark)
        {
            writer.WriteNumber("dark", dark);
        }

        writer.WriteEndObject();
    }
}

/// <summary>
///     A surface fill colour per theme variant, matching the shape of the top-level <c>colours</c> section.
///     Each value is #RRGGBB(AA) or the literal "accent"; either variant may be omitted to leave that
///     variant's theme fill untouched.
/// </summary>
public sealed class SkinSurfaceColour
{
    /// <summary>Light-variant fill colour; null leaves the light theme's own fill.</summary>
    public string? Light { get; set; }

    /// <summary>Dark-variant fill colour; null leaves the dark theme's own fill.</summary>
    public string? Dark { get; set; }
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
    /// <summary>The app UI face — its bundled family and optional per-role size overrides.</summary>
    public SkinFace? Default { get; set; }

    /// <summary>The monospace face — its bundled family and optional per-role size overrides.</summary>
    public SkinFace? Mono { get; set; }

    /// <summary>Accessibility-zoom multiplier over the type + height scale. Parsed now; applied in a later phase.</summary>
    public double UiScale { get; set; } = 1.0;
}

/// <summary>
///     One font face in a skin: the bundled family <see cref="Face" /> plus optional per-role size overrides
///     (px), keyed by the bare role name (no family suffix). The regular face takes
///     <c>
///         title, subtitle,
///         heading, body, label, caption, description, micro
///     </c>
///     ; the mono face takes <c>body, label, caption</c>.
///     A role maps to the <c>&lt;Role&gt;TextRegular</c> / <c>&lt;Role&gt;TextMono</c> app token; an unknown
///     role is ignored. Any role left out keeps its App.axaml default.
/// </summary>
public sealed class SkinFace
{
    /// <summary>Bundled family name for this face (e.g. "Inter").</summary>
    public string? Face { get; set; }

    /// <summary>Optional role → px size overrides for this face.</summary>
    public Dictionary<string, double>? Sizes { get; set; }
}

public sealed class SkinLayout
{
    /// <summary>"top" or "bottom"; anything else falls back to the default (bottom).</summary>
    public string? TransportPosition { get; set; }

    /// <summary>"left" or "right"; parsed now, applied in a later phase.</summary>
    public string? EditorSide { get; set; }

    /// <summary>
    ///     Width in px of the collapsed editor icon rail. A skin's border padding eats into the rail, so the
    ///     width that clears the icons differs per skin; absent keeps the shell's built-in default.
    /// </summary>
    public double? CollapsedEditorWidth { get; set; }
}