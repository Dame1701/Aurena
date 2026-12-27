// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Skins;
using Aurena.Skins;
using Avalonia.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Skins;

public sealed class OrnamentStyleBuilderTests
{
    private static readonly Color Accent = Color.FromRgb(0xFF, 0x7A, 0x18);

    // No skin folder, so no bitmap is ever requested, and a fixed accent.
    private static OrnamentStyleBuilder Builder() => new(NullLogger.Instance, Accent, null, _ => null);

    [Fact]
    public void A_border_with_no_new_fields_builds_a_plain_style()
    {
        // Act
        var style = Builder().Build(new SkinBorder { Gap = 3, Padding = 7, CornerSize = 16 });

        // Assert
        Assert.Equal(3, style.Gap);
        Assert.Equal(7, style.Padding);
        Assert.Equal(16, style.CornerSize);
        Assert.Null(style.Thickness);
        Assert.Null(style.Stroke);
        Assert.Null(style.Fill);
        Assert.Null(style.Glow);
        Assert.Null(style.Pattern);
        Assert.Null(style.Image);
    }

    [Fact]
    public void Accent_stops_resolve_to_the_live_accent_per_variant()
    {
        // Arrange
        var border = new SkinBorder
        {
            Stroke = new SkinBrush { Light = ["accent"], Dark = ["#000000", "accent"], Angle = 45 }
        };

        // Act
        var stroke = Builder().Build(border).Stroke!;

        // Assert
        Assert.Equal([Accent], stroke.Light);
        Assert.Equal([Color.FromRgb(0, 0, 0), Accent], stroke.Dark);
        Assert.Equal(45, stroke.Angle);
    }

    [Fact]
    public void A_variant_left_out_of_a_brush_is_absent_for_that_variant()
    {
        // Act
        var stroke = Builder().Build(new SkinBorder { Stroke = new SkinBrush { Dark = ["#FFFFFF"] } }).Stroke!;

        // Assert
        Assert.Null(stroke.Light);
        Assert.Equal(90, stroke.Angle);
    }

    [Fact]
    public void An_invalid_colour_stop_is_dropped_and_a_brush_with_none_left_is_absent()
    {
        // Act
        var style = Builder().Build(new SkinBorder
        {
            Stroke = new SkinBrush { Light = ["#FFFFFF", "nonsense"], Dark = ["nonsense"] }
        });

        // Assert
        Assert.Equal([Color.FromRgb(255, 255, 255)], style.Stroke!.Light);
        Assert.Null(style.Stroke.Dark);
    }

    [Fact]
    public void Glow_defaults_to_radius_eight_and_full_opacity_and_clamps_opacity()
    {
        // Act
        var plain = Builder().Build(new SkinBorder { Glow = new SkinBorderGlow() }).Glow!;
        var clamped = Builder().Build(new SkinBorder { Glow = new SkinBorderGlow { Opacity = 3 } }).Glow!;

        // Assert
        Assert.Equal(8, plain.Radius);
        Assert.Equal(1, plain.Opacity);
        Assert.Null(plain.Colour);
        Assert.Equal(1, clamped.Opacity);
    }

    [Fact]
    public void A_pattern_without_a_positive_size_is_skipped()
    {
        // Act
        var style = Builder().Build(new SkinBorder { Pattern = new SkinBorderPattern { Line = "M 0,0 L 4,0" } });

        // Assert
        Assert.Null(style.Pattern);
    }

    [Fact]
    public void An_image_that_cannot_be_loaded_is_skipped()
    {
        // Act
        var style = Builder().Build(new SkinBorder
        {
            Image = new SkinBorderImage { Source = "missing.png", Slice = [4, 4, 4, 4] }
        });

        // Assert
        Assert.Null(style.Image);
    }

    [Fact]
    public void The_inset_is_carried_into_the_style_and_absent_is_none()
    {
        // Act
        var inset = Builder().Build(new SkinBorder { Inset = 6 }).Inset;
        var none = Builder().Build(new SkinBorder()).Inset;

        // Assert
        Assert.Equal(6, inset);
        Assert.Equal(0, none);
    }

    [Fact]
    public void The_outline_is_drawn_unless_the_border_turns_it_off()
    {
        // Act
        var off = Builder().Build(new SkinBorder { Outline = false }).Outline;
        var unset = Builder().Build(new SkinBorder()).Outline;

        // Assert
        Assert.False(off);
        Assert.True(unset);
    }

    [Fact]
    public void A_per_shape_brush_builds_a_per_shape_paint_and_the_default_spans_the_frame()
    {
        // Act
        var perShape = Builder().Build(new SkinBorder { Fill = new SkinBrush { Dark = ["#FFFFFF", "#000000"], Space = "shape" } }).Fill!;
        var frame = Builder().Build(new SkinBorder { Fill = new SkinBrush { Dark = ["#FFFFFF", "#000000"] } }).Fill!;

        // Assert
        Assert.True(perShape.PerShape);
        Assert.False(frame.PerShape);
    }

    [Fact]
    public void Depth_defaults_to_the_inset_gap_and_line_and_a_skin_can_set_it()
    {
        // Act
        var derived = Builder().Build(new SkinBorder { Inset = 5, Gap = 3, Thickness = 2 }).Depth;
        var explicitDepth = Builder().Build(new SkinBorder { Inset = 5, Depth = 22 }).Depth;

        // Assert
        Assert.Equal(10, derived);
        Assert.Equal(22, explicitDepth);
    }

    [Fact]
    public void A_shadow_falls_down_and_to_the_right_by_default_and_is_clamped()
    {
        // Act
        var plain = Builder().Build(new SkinBorder { Shadow = new SkinBorderShadow() }).Shadow!;
        var clamped = Builder().Build(new SkinBorder { Shadow = new SkinBorderShadow { Opacity = 4, Radius = -2 } }).Shadow!;

        // Assert
        Assert.True(plain.X > 0 && plain.Y > 0);
        Assert.Equal(1, clamped.Opacity);
        Assert.Equal(0, clamped.Radius);
    }
}
