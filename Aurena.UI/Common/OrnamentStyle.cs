// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Aurena.UI.Common;

/// <summary>
///     Everything an <see cref="OrnamentFrame" /> draws, already resolved: geometries parsed, "accent" colours
///     turned into real ones, images loaded. Public only because Aurena.App's skin applier builds it from a
///     skin's <c>border</c> block and hands it to the frames through a resource. A null member is "not set":
///     the frame then draws its plain default for that piece.
/// </summary>
public sealed record OrnamentStyle
{
    /// <summary>Side of the corner box; null follows the frame's corner radius.</summary>
    public double? CornerSize { get; init; }

    public Geometry? Corner { get; init; }

    public Geometry? CornerFill { get; init; }

    public Geometry? Edge { get; init; }

    public Geometry? EdgeFill { get; init; }

    public double EdgeSize { get; init; }

    public Geometry? Accent { get; init; }

    public Geometry? AccentFill { get; init; }

    /// <summary>Inset in DIPs of the concentric inner line; 0 is a single line.</summary>
    public double Gap { get; init; }

    public double Padding { get; init; }

    /// <summary>How far in from the bounds the whole frame is drawn; shapes may protrude into this margin.</summary>
    public double Inset { get; init; }

    /// <summary>Whether the straight runs between the corners are drawn; false leaves only the shapes.</summary>
    public bool Outline { get; init; } = true;

    /// <summary>How far from the bounds the ornament visibly reaches in, in DIPs.</summary>
    public double Depth { get; init; }

    /// <summary>Stroke width in DIPs; null follows the frame's border thickness.</summary>
    public double? Thickness { get; init; }

    /// <summary>Line paint; null follows the frame's border brush.</summary>
    public OrnamentPaint? Stroke { get; init; }

    /// <summary>Fill paint; null matches the resolved stroke.</summary>
    public OrnamentPaint? Fill { get; init; }

    public OrnamentCorners? Corners { get; init; }

    public OrnamentPattern? Pattern { get; init; }

    public OrnamentGlow? Glow { get; init; }

    /// <summary>The shadow the frame casts onto what lies beneath it, or none.</summary>
    public OrnamentShadow? Shadow { get; init; }

    public OrnamentImage? Image { get; init; }
}

/// <summary>A colour or gradient per theme variant; a null variant is absent for that variant.</summary>
/// <param name="Light">Light-variant stops: one is solid, several are an evenly spaced gradient.</param>
/// <param name="Dark">Dark-variant stops.</param>
/// <param name="Angle">Gradient direction in degrees: 0 left-to-right, 90 top-to-bottom.</param>
/// <param name="PerShape">The gradient spans each placed shape's bounds rather than the whole frame.</param>
public sealed record OrnamentPaint(IReadOnlyList<Color>? Light, IReadOnlyList<Color>? Dark, double Angle = 90, bool PerShape = false)
{
    /// <summary>The stops for one variant, or null when this paint is absent there.</summary>
    internal IReadOnlyList<Color>? StopsFor(bool dark)
    {
        var stops = dark ? Dark : Light;
        return stops is { Count: > 0 } ? stops : null;
    }
}

/// <summary>An outline and its filled companion in one box.</summary>
public sealed record OrnamentShape(Geometry? Line, Geometry? Fill);

/// <summary>Per-corner replacements, authored top-left and mirrored into place; null keeps the border's corner.</summary>
public sealed record OrnamentCorners(
    OrnamentShape? TopLeft,
    OrnamentShape? TopRight,
    OrnamentShape? BottomRight,
    OrnamentShape? BottomLeft);

/// <summary>A motif tiled along each straight run of the outer edge.</summary>
public sealed record OrnamentPattern(Geometry? Line, Geometry? Fill, double Size, double Spacing);

/// <summary>A glow around the overlay; a null colour glows in the resolved stroke colour.</summary>
public sealed record OrnamentGlow(OrnamentPaint? Colour, double Radius, double Opacity);

/// <summary>An offset drop shadow under the frame; a null colour is black.</summary>
public sealed record OrnamentShadow(OrnamentPaint? Colour, double Radius, double Opacity, double X, double Y);

/// <summary>How a 9-slice image fills its edge runs.</summary>
public enum OrnamentImageEdges
{
    Stretch,
    Repeat
}

/// <summary>A 9-slice border image per variant, with insets in image pixels.</summary>
/// <param name="Light">Bitmap for the light variant; null draws nothing there.</param>
/// <param name="Dark">Bitmap for the dark variant; null draws nothing there.</param>
/// <param name="Slice">Insets in image pixels (left, top, right, bottom).</param>
/// <param name="Edges">Whether the edge slices stretch or tile.</param>
/// <param name="Scale">Image pixels per DIP.</param>
/// <param name="FillCentre">Whether the centre slice is painted under the content.</param>
public sealed record OrnamentImage(
    Bitmap? Light,
    Bitmap? Dark,
    Thickness Slice,
    OrnamentImageEdges Edges,
    double Scale,
    bool FillCentre);
