// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Aurena.Core.Skins;

/// <summary>
///     A vector frame border for the shell's panels, drawn by <c>OrnamentFrame</c>. A skin authors just the
///     top-left corner (in a <see cref="CornerSize" /> box) and, optionally, a centre motif for the straight
///     edges; the control mirrors the corner to all four and flexes the edges around the motif. Strokes, fills,
///     a glow, a tiled pattern and a 9-slice image build on that. Every field is optional — a missing one keeps
///     the control's plain rounded-rectangle default. Paths are SVG path data.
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

    /// <summary>
    ///     How far in from the panel's edge the frame is drawn, in DIPs: the fill, image, lines and pattern all
    ///     move in, so a corner or accent shape authored at negative coordinates protrudes beyond the frame.
    /// </summary>
    public double? Inset { get; set; }

    /// <summary>
    ///     Whether to draw the frame's straight outline (the runs between the corners). False leaves only the
    ///     shapes, for a border image that draws its own edges; absent is true.
    /// </summary>
    public bool? Outline { get; set; }

    /// <summary>
    ///     How far, in DIPs from the panel's edge, the ornament visibly reaches in. Used to balance the gaps either
    ///     side of the editor icon bar; absent is the inset plus the double-line gap plus the line thickness.
    /// </summary>
    public double? Depth { get; set; }

    /// <summary>Stroke width in DIPs; absent is 1.</summary>
    public double? Thickness { get; set; }

    /// <summary>Line colour or gradient per variant; absent keeps the frame's own divider colour.</summary>
    public SkinBrush? Stroke { get; set; }

    /// <summary>Colour or gradient of the filled shapes; absent matches the resolved stroke.</summary>
    public SkinBrush? Fill { get; set; }

    /// <summary>Filled companion to <see cref="Corner" />, authored and mirrored identically.</summary>
    public string? CornerFill { get; set; }

    /// <summary>Filled companion to <see cref="Edge" />, authored and stamped identically.</summary>
    public string? EdgeFill { get; set; }

    /// <summary>Filled companion to <see cref="Accent" />, authored and stamped identically.</summary>
    public string? AccentFill { get; set; }

    /// <summary>Per-corner replacements for <see cref="Corner" />, each authored top-left and mirrored into place.</summary>
    public SkinBorderCorners? Corners { get; set; }

    /// <summary>A motif tiled along every straight run of the outer edge.</summary>
    public SkinBorderPattern? Pattern { get; set; }

    /// <summary>A soft glow around everything the frame draws.</summary>
    public SkinBorderGlow? Glow { get; set; }

    /// <summary>A shadow the frame casts onto what lies beneath it; absent is none.</summary>
    public SkinBorderShadow? Shadow { get; set; }

    /// <summary>A 9-slice border image.</summary>
    public SkinBorderImage? Image { get; set; }

    // Fields a per-panel entry wrote as an explicit JSON null: "none for this panel", as opposed to absent
    // (fall back to the shared border). Filled by SkinBordersConverter, since a plain deserialise cannot tell
    // the two apart.
    internal HashSet<string> ExplicitNulls { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     A panel's effective border: each field of <paramref name="panel" /> if it sets one, else the
    ///     matching field of <paramref name="baseline" /> — unless the panel wrote that field as JSON null, which
    ///     means "none for this panel". Nested objects (<see cref="Corners" />, <see cref="Pattern" />,
    ///     <see cref="Glow" />, <see cref="Image" />) fall back whole, never field by field.
    /// </summary>
    public static SkinBorder? Layer(SkinBorder? panel, SkinBorder? baseline)
    {
        if (panel is null || baseline is null)
        {
            return panel ?? baseline;
        }

        T? Pick<T>(string field, T? own, T? shared) =>
            own is not null || panel.ExplicitNulls.Contains(field) ? own : shared;

        return new SkinBorder
        {
            Corner = Pick(nameof(Corner), panel.Corner, baseline.Corner),
            CornerSize = Pick(nameof(CornerSize), panel.CornerSize, baseline.CornerSize),
            Edge = Pick(nameof(Edge), panel.Edge, baseline.Edge),
            EdgeSize = Pick(nameof(EdgeSize), panel.EdgeSize, baseline.EdgeSize),
            Gap = Pick(nameof(Gap), panel.Gap, baseline.Gap),
            Accent = Pick(nameof(Accent), panel.Accent, baseline.Accent),
            Padding = Pick(nameof(Padding), panel.Padding, baseline.Padding),
            Inset = Pick(nameof(Inset), panel.Inset, baseline.Inset),
            Outline = Pick(nameof(Outline), panel.Outline, baseline.Outline),
            Depth = Pick(nameof(Depth), panel.Depth, baseline.Depth),
            Thickness = Pick(nameof(Thickness), panel.Thickness, baseline.Thickness),
            Stroke = Pick(nameof(Stroke), panel.Stroke, baseline.Stroke),
            Fill = Pick(nameof(Fill), panel.Fill, baseline.Fill),
            CornerFill = Pick(nameof(CornerFill), panel.CornerFill, baseline.CornerFill),
            EdgeFill = Pick(nameof(EdgeFill), panel.EdgeFill, baseline.EdgeFill),
            AccentFill = Pick(nameof(AccentFill), panel.AccentFill, baseline.AccentFill),
            Corners = Pick(nameof(Corners), panel.Corners, baseline.Corners),
            Pattern = Pick(nameof(Pattern), panel.Pattern, baseline.Pattern),
            Glow = Pick(nameof(Glow), panel.Glow, baseline.Glow),
            Shadow = Pick(nameof(Shadow), panel.Shadow, baseline.Shadow),
            Image = Pick(nameof(Image), panel.Image, baseline.Image)
        };
    }
}

/// <summary>
///     Per-panel border overrides for the three shell frames. In an entry, a field written as JSON
///     <c>null</c> means "none for this panel"; a field left out falls back to the shared border.
/// </summary>
[JsonConverter(typeof(SkinBordersConverter))]
public sealed class SkinBorders
{
    /// <summary>The editor panel frame.</summary>
    public SkinBorder? Editor { get; set; }

    /// <summary>The main media-tab frame.</summary>
    public SkinBorder? Tabs { get; set; }

    /// <summary>The player transport frame.</summary>
    public SkinBorder? Transport { get; set; }
}

/// <summary>
///     A colour or linear gradient per theme variant. Each variant is a colour string (#RRGGBB(AA) or
///     "accent") or an array of them — a gradient with evenly spaced stops. A variant left out is absent.
/// </summary>
public sealed class SkinBrush
{
    /// <summary>Light-variant colour stops; one is a solid colour, several a gradient.</summary>
    [JsonConverter(typeof(SkinColourStopsConverter))]
    public string[]? Light { get; set; }

    /// <summary>Dark-variant colour stops; one is a solid colour, several a gradient.</summary>
    [JsonConverter(typeof(SkinColourStopsConverter))]
    public string[]? Dark { get; set; }

    /// <summary>Gradient direction in degrees across the frame's bounds: 0 left-to-right, 90 (default) top-to-bottom.</summary>
    public double? Angle { get; set; }

    /// <summary>
    ///     What a gradient spans: "frame" (default), the whole frame, or "shape", each placed shape's own bounds,
    ///     so every motif is shaded on its own. Either way the direction is the frame's, whatever the placement.
    /// </summary>
    public string? Space { get; set; }
}

/// <summary>Per-corner outline/fill replacements; a missing corner uses the border's <c>corner</c>/<c>cornerFill</c>.</summary>
public sealed class SkinBorderCorners
{
    public SkinBorderShape? TopLeft { get; set; }

    public SkinBorderShape? TopRight { get; set; }

    public SkinBorderShape? BottomRight { get; set; }

    public SkinBorderShape? BottomLeft { get; set; }
}

/// <summary>An outline and its filled companion, both SVG path data in the same box.</summary>
public sealed class SkinBorderShape
{
    public string? Line { get; set; }

    public string? Fill { get; set; }
}

/// <summary>
///     A motif tiled along each straight run of the outer edge, authored along the top edge from (0,0) to
///     (<see cref="Size" />,0), bulging inward (+y).
/// </summary>
public sealed class SkinBorderPattern
{
    public string? Line { get; set; }

    public string? Fill { get; set; }

    /// <summary>Length of one tile along the edge.</summary>
    public double? Size { get; set; }

    /// <summary>Extra gap between tiles; absent is 0.</summary>
    public double? Spacing { get; set; }
}

/// <summary>A soft glow drawn around the frame.</summary>
public sealed class SkinBorderGlow
{
    /// <summary>Glow colour; absent uses the resolved stroke colour. A gradient glows in its first stop.</summary>
    public SkinBrush? Colour { get; set; }

    /// <summary>Blur radius in DIPs; absent is 8.</summary>
    public double? Radius { get; set; }

    /// <summary>Glow opacity 0..1; absent is 1.</summary>
    public double? Opacity { get; set; }
}

/// <summary>A shadow the frame casts down and to the side onto the content and backdrop beneath it.</summary>
public sealed class SkinBorderShadow
{
    /// <summary>Shadow colour; absent is black. A gradient uses its first stop.</summary>
    public SkinBrush? Colour { get; set; }

    /// <summary>Blur radius in DIPs; absent is 8.</summary>
    public double? Radius { get; set; }

    /// <summary>Shadow opacity 0..1; absent is 0.6.</summary>
    public double? Opacity { get; set; }

    /// <summary>Horizontal offset in DIPs, positive to the right; absent is 3.</summary>
    public double? X { get; set; }

    /// <summary>Vertical offset in DIPs, positive downwards; absent is 5.</summary>
    public double? Y { get; set; }
}

/// <summary>A 9-slice border image: corners drawn unscaled, edges stretched or tiled.</summary>
public sealed class SkinBorderImage
{
    /// <summary>Skin-relative path to the image, shared by both variants unless <see cref="SourceLight" /> overrides it.</summary>
    public string? Source { get; set; }

    /// <summary>Light-variant image; falls back to <see cref="Source" />.</summary>
    public string? SourceLight { get; set; }

    /// <summary>Slice insets in image pixels, as [top, right, bottom, left]; a number slices all four sides equally.</summary>
    [JsonConverter(typeof(SkinSliceConverter))]
    public double[]? Slice { get; set; }

    /// <summary>"stretch" (default) or "repeat".</summary>
    public string? Edges { get; set; }

    /// <summary>Image pixels per DIP: 1 (default), or 2 for @2x art.</summary>
    public double? Scale { get; set; }

    /// <summary>Also paint the centre of the image under the content.</summary>
    public bool FillCentre { get; set; }
}

// Reads colour stops written as one string or an array of strings.
internal sealed class SkinColourStopsConverter : JsonConverter<string[]>
{
    public override string[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return [reader.GetString()!];
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("A border brush variant must be a colour string or an array of colour strings.");
        }

        var stops = new List<string>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            stops.Add(reader.GetString() ?? throw new JsonException("A border brush stop cannot be null."));
        }

        return [.. stops];
    }

    public override void Write(Utf8JsonWriter writer, string[] value, JsonSerializerOptions options)
    {
        if (value.Length == 1)
        {
            writer.WriteStringValue(value[0]);
            return;
        }

        writer.WriteStartArray();
        foreach (var stop in value)
        {
            writer.WriteStringValue(stop);
        }

        writer.WriteEndArray();
    }
}

// Reads a 9-slice inset written as one number or a CSS-style array of 1, 2 or 4 numbers; yields [top, right, bottom, left].
internal sealed class SkinSliceConverter : JsonConverter<double[]>
{
    public override double[]? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            var all = reader.GetDouble();
            return [all, all, all, all];
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("A border image slice must be a number or an array of 1, 2 or 4 numbers.");
        }

        var values = new List<double>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            values.Add(reader.GetDouble());
        }

        return values.Count switch
        {
            1 => [values[0], values[0], values[0], values[0]],
            2 => [values[0], values[1], values[0], values[1]],
            4 => [.. values],
            _ => throw new JsonException("A border image slice array must hold 1, 2 or 4 numbers.")
        };
    }

    public override void Write(Utf8JsonWriter writer, double[] value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var inset in value)
        {
            writer.WriteNumberValue(inset);
        }

        writer.WriteEndArray();
    }
}

// Reads the per-panel borders, recording which fields each entry wrote as an explicit null so SkinBorder.Layer
// can tell "none for this panel" from "not mentioned".
internal sealed class SkinBordersConverter : JsonConverter<SkinBorders>
{
    public override SkinBorders Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("Skin borders must be an object with editor, tabs and transport entries.");
        }

        var borders = new SkinBorders();
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var panel = ReadPanel(entry.Value, options);
            if (string.Equals(entry.Name, "editor", StringComparison.OrdinalIgnoreCase))
            {
                borders.Editor = panel;
            }
            else if (string.Equals(entry.Name, "tabs", StringComparison.OrdinalIgnoreCase))
            {
                borders.Tabs = panel;
            }
            else if (string.Equals(entry.Name, "transport", StringComparison.OrdinalIgnoreCase))
            {
                borders.Transport = panel;
            }
        }

        return borders;
    }

    private static SkinBorder? ReadPanel(JsonElement element, JsonSerializerOptions options)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var border = element.Deserialize((JsonTypeInfo<SkinBorder>)options.GetTypeInfo(typeof(SkinBorder)));
        foreach (var field in element.EnumerateObject().Where(f => f.Value.ValueKind == JsonValueKind.Null))
        {
            border?.ExplicitNulls.Add(field.Name);
        }

        return border;
    }

    public override void Write(Utf8JsonWriter writer, SkinBorders value, JsonSerializerOptions options)
    {
        var borderInfo = (JsonTypeInfo<SkinBorder>)options.GetTypeInfo(typeof(SkinBorder));
        writer.WriteStartObject();
        foreach (var (name, border) in new[] { ("editor", value.Editor), ("tabs", value.Tabs), ("transport", value.Transport) })
        {
            if (border is not null)
            {
                writer.WritePropertyName(name);
                JsonSerializer.Serialize(writer, border, borderInfo);
            }
        }

        writer.WriteEndObject();
    }
}
