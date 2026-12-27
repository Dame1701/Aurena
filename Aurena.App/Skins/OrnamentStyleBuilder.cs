// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Skins;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;

namespace Aurena.Skins;

// Turns a skin's authored border (strings and numbers) into the OrnamentStyle the frames draw: parses the SVG
// paths, resolves "accent" colours against the live accent and loads the skin-relative border images. A piece
// that is invalid or missing is warned about and left out; the rest of the border still applies.
internal sealed class OrnamentStyleBuilder(
    ILogger logger, Color accent, string? skinFolder, Func<string, Bitmap?> loadBitmap)
{
    private const double DefaultGlowRadius = 8;

    public OrnamentStyle Build(SkinBorder border) => new()
    {
        CornerSize = border.CornerSize,
        Corner = ParseGeometry(border.Corner, "corner"),
        CornerFill = ParseGeometry(border.CornerFill, "cornerFill"),
        Edge = ParseGeometry(border.Edge, "edge"),
        EdgeFill = ParseGeometry(border.EdgeFill, "edgeFill"),
        EdgeSize = border.EdgeSize ?? 0,
        Accent = ParseGeometry(border.Accent, "accent"),
        AccentFill = ParseGeometry(border.AccentFill, "accentFill"),
        Gap = border.Gap ?? 0,
        Padding = border.Padding ?? 0,
        Inset = border.Inset ?? 0,
        Outline = border.Outline ?? true,
        Depth = border.Depth ?? (border.Inset ?? 0) + (border.Gap ?? 0) + (border.Thickness ?? 1),
        Thickness = border.Thickness,
        Stroke = ResolvePaint(border.Stroke, "stroke"),
        Fill = ResolvePaint(border.Fill, "fill"),
        Corners = BuildCorners(border.Corners),
        Pattern = BuildPattern(border.Pattern),
        Glow = BuildGlow(border.Glow),
        Shadow = BuildShadow(border.Shadow),
        Image = BuildImage(border.Image)
    };

    private OrnamentCorners? BuildCorners(SkinBorderCorners? corners) =>
        corners is null
            ? null
            : new OrnamentCorners(
                BuildShape(corners.TopLeft, "corners.topLeft"),
                BuildShape(corners.TopRight, "corners.topRight"),
                BuildShape(corners.BottomRight, "corners.bottomRight"),
                BuildShape(corners.BottomLeft, "corners.bottomLeft"));

    private OrnamentShape? BuildShape(SkinBorderShape? shape, string name) =>
        shape is null
            ? null
            : new OrnamentShape(ParseGeometry(shape.Line, $"{name}.line"), ParseGeometry(shape.Fill, $"{name}.fill"));

    private OrnamentPattern? BuildPattern(SkinBorderPattern? pattern)
    {
        if (pattern is null)
        {
            return null;
        }

        if (pattern.Size is not > 0)
        {
            logger.LogWarning("Skin border pattern needs a positive size; skipped");
            return null;
        }

        var line = ParseGeometry(pattern.Line, "pattern.line");
        var fill = ParseGeometry(pattern.Fill, "pattern.fill");
        return line is null && fill is null
            ? null
            : new OrnamentPattern(line, fill, pattern.Size.Value, Math.Max(0, pattern.Spacing ?? 0));
    }

    private OrnamentGlow? BuildGlow(SkinBorderGlow? glow) =>
        glow is null
            ? null
            : new OrnamentGlow(
                ResolvePaint(glow.Colour, "glow.colour"),
                Math.Max(0, glow.Radius ?? DefaultGlowRadius),
                Math.Clamp(glow.Opacity ?? 1.0, 0.0, 1.0));

    private OrnamentShadow? BuildShadow(SkinBorderShadow? shadow) =>
        shadow is null
            ? null
            : new OrnamentShadow(
                ResolvePaint(shadow.Colour, "shadow.colour"),
                Math.Max(0, shadow.Radius ?? 8),
                Math.Clamp(shadow.Opacity ?? 0.6, 0.0, 1.0),
                shadow.X ?? 3,
                shadow.Y ?? 5);

    private OrnamentImage? BuildImage(SkinBorderImage? image)
    {
        if (image is null)
        {
            return null;
        }

        if (image.Slice is not { Length: 4 } slice)
        {
            logger.LogWarning("Skin border image needs a slice; skipped");
            return null;
        }

        var light = LoadImage(image.SourceLight ?? image.Source);
        var dark = LoadImage(image.Source);
        return light is null && dark is null
            ? null
            : new OrnamentImage(
                light,
                dark,
                new Thickness(slice[3], slice[0], slice[1], slice[2]),
                string.Equals(image.Edges, "repeat", StringComparison.OrdinalIgnoreCase)
                    ? OrnamentImageEdges.Repeat
                    : OrnamentImageEdges.Stretch,
                image.Scale is > 0 ? image.Scale.Value : 1.0,
                image.FillCentre);
    }

    private Bitmap? LoadImage(string? relativePath) =>
        string.IsNullOrWhiteSpace(relativePath) || skinFolder is null
            ? null
            : loadBitmap(Path.Combine(skinFolder, relativePath));

    private OrnamentPaint? ResolvePaint(SkinBrush? brush, string name)
    {
        if (brush is null)
        {
            return null;
        }

        var light = ResolveStops(brush.Light, name);
        var dark = ResolveStops(brush.Dark, name);
        return light is null && dark is null ? null : new OrnamentPaint(light, dark, brush.Angle ?? 90, string.Equals(brush.Space, "shape", StringComparison.OrdinalIgnoreCase));
    }

    private List<Color>? ResolveStops(string[]? stops, string name)
    {
        if (stops is null)
        {
            return null;
        }

        var colours = new List<Color>(stops.Length);
        foreach (var stop in stops)
        {
            if (SkinService.TryResolveColour(stop, accent, out var colour))
            {
                colours.Add(colour);
            }
            else
            {
                logger.LogWarning("Skin border {Name} colour '{Value}' is not a valid colour; ignored", name, stop);
            }
        }

        return colours.Count > 0 ? colours : null;
    }

    private Geometry? ParseGeometry(string? pathData, string name)
    {
        if (string.IsNullOrWhiteSpace(pathData))
        {
            return null;
        }

        try
        {
            return Geometry.Parse(pathData);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Skin border path for '{Name}' is not valid geometry; skipped", name);
            return null;
        }
    }
}
