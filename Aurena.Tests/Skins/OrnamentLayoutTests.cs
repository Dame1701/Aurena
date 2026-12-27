// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Media;

namespace Aurena.Tests.Skins;

public sealed class OrnamentLayoutTests
{
    [Fact]
    public void Pattern_tiles_are_whole_and_centred_in_the_run()
    {
        // Act: 100 long, 10-wide tiles, no gap, no spacing -> ten tiles filling the run exactly.
        var starts = OrnamentLayout.PatternTileStarts(100, 0, 10, 0);

        // Assert
        Assert.Equal([0, 10, 20, 30, 40, 50, 60, 70, 80, 90], starts);
    }

    [Fact]
    public void Leftover_length_is_split_evenly_either_side_of_the_tiles()
    {
        // Act: 35 long fits three 10-wide tiles with 5 to spare, so 2.5 either side.
        var starts = OrnamentLayout.PatternTileStarts(35, 0, 10, 0);

        // Assert
        Assert.Equal([2.5, 12.5, 22.5], starts);
    }

    [Fact]
    public void Spacing_goes_between_tiles_but_not_at_the_ends()
    {
        // Act: three 10-wide tiles with 5 between = 40 used of 50, so 5 margin each side.
        var starts = OrnamentLayout.PatternTileStarts(50, 0, 10, 5);

        // Assert
        Assert.Equal([5, 20, 35], starts);
    }

    [Fact]
    public void The_centre_gap_is_skipped_and_each_side_is_tiled_separately()
    {
        // Act: 100 long with a 20 gap leaves two 40 runs of 4 tiles each, either side of 40..60.
        var starts = OrnamentLayout.PatternTileStarts(100, 20, 10, 0);

        // Assert
        Assert.Equal([0, 10, 20, 30, 60, 70, 80, 90], starts);
    }

    [Fact]
    public void A_run_too_short_for_one_tile_gets_none()
    {
        // Act / Assert
        Assert.Empty(OrnamentLayout.PatternTileStarts(8, 0, 10, 0));
        Assert.Empty(OrnamentLayout.PatternTileStarts(100, 0, 0, 0));
    }

    [Fact]
    public void A_gap_as_long_as_the_edge_is_ignored()
    {
        // Act: the motif does not fit, so the edge is one run (matching how the frame draws one straight line).
        var starts = OrnamentLayout.PatternTileStarts(20, 20, 10, 0);

        // Assert
        Assert.Equal([0, 10], starts);
    }

    [Fact]
    public void Stretch_slices_keep_corners_unscaled_and_stretch_edges_and_centre()
    {
        // Arrange: a 30x30 image sliced 10 on every side, over a 100x60 frame at 1 px per DIP.
        var image = new PixelSize(30, 30);

        // Act
        var parts = OrnamentLayout.NineSlice(new Size(100, 60), image, new Thickness(10), 1, OrnamentImageEdges.Stretch);

        // Assert
        Assert.Equal(9, parts.Count);
        Assert.Contains(parts, p => p.Source == new Rect(0, 0, 10, 10) && p.Dest == new Rect(0, 0, 10, 10));
        Assert.Contains(parts, p => p.Source == new Rect(20, 20, 10, 10) && p.Dest == new Rect(90, 50, 10, 10));
        Assert.Contains(parts, p => p.Source == new Rect(10, 0, 10, 10) && p.Dest == new Rect(10, 0, 80, 10));
        Assert.Contains(parts, p => p.Source == new Rect(0, 10, 10, 10) && p.Dest == new Rect(0, 10, 10, 40));
        Assert.Single(parts, p => p.IsCentre && p.Dest == new Rect(10, 10, 80, 40));
    }

    [Fact]
    public void A_scale_of_two_halves_the_drawn_slice_sizes()
    {
        // Arrange: @2x art, 20px slices draw 10 DIPs wide.
        var image = new PixelSize(60, 60);

        // Act
        var parts = OrnamentLayout.NineSlice(new Size(100, 100), image, new Thickness(20), 2, OrnamentImageEdges.Stretch);

        // Assert
        Assert.Contains(parts, p => p.Source == new Rect(0, 0, 20, 20) && p.Dest == new Rect(0, 0, 10, 10));
        Assert.Contains(parts, p => p.Source == new Rect(20, 0, 20, 20) && p.Dest == new Rect(10, 0, 80, 10));
    }

    [Fact]
    public void Repeated_edges_tile_whole_pieces_and_clip_the_last_to_the_run()
    {
        // Arrange: 40x30 image, 10px slices -> a 20px-wide edge tile; the top run is 50 DIPs long at scale 1.
        var image = new PixelSize(40, 30);

        // Act
        var top = OrnamentLayout.NineSlice(new Size(70, 40), image, new Thickness(10), 1, OrnamentImageEdges.Repeat)
            .Where(p => p.Dest.Y == 0 && p.Dest.Height == 10 && p.Dest.X >= 10 && p.Dest.Right <= 60)
            .OrderBy(p => p.Dest.X)
            .ToList();

        // Assert: tiles at 10, 30 (full) and 50 (clipped to 10 wide, with the source clipped to match).
        Assert.Equal([10, 30, 50], top.Select(p => p.Dest.X));
        Assert.Equal([20, 20, 10], top.Select(p => p.Dest.Width));
        Assert.Equal([20, 20, 10], top.Select(p => p.Source.Width));
    }

    [Fact]
    public void Repeated_edges_at_scale_two_tile_in_dips()
    {
        // Arrange: 40x30 @2x, 10px slices -> 5 DIP corners and a 10 DIP edge tile; the top run is 30 DIPs.
        var image = new PixelSize(40, 30);

        // Act
        var top = OrnamentLayout.NineSlice(new Size(40, 40), image, new Thickness(10), 2, OrnamentImageEdges.Repeat)
            .Where(p => p.Dest.Y == 0 && p.Dest.Height == 5 && p.Dest.X >= 5 && p.Dest.Right <= 35)
            .ToList();

        // Assert
        Assert.Equal(3, top.Count);
        Assert.All(top, p => Assert.Equal(10, p.Dest.Width));
        Assert.All(top, p => Assert.Equal(20, p.Source.Width));
    }

    [Fact]
    public void Slices_with_no_room_are_left_out()
    {
        // Arrange: a zero-width centre in the image (slices meet) has nothing to draw.
        var image = new PixelSize(20, 20);

        // Act
        var parts = OrnamentLayout.NineSlice(new Size(100, 100), image, new Thickness(10), 1, OrnamentImageEdges.Stretch);

        // Assert
        Assert.Equal(4, parts.Count);
    }

    [Fact]
    public void A_zero_degree_gradient_runs_left_to_right_through_the_middle()
    {
        // Act
        var (start, end) = OrnamentLayout.GradientLine(new Size(100, 50), 0);

        // Assert
        Assert.Equal(new Point(0, 25), start);
        Assert.Equal(new Point(100, 25), end);
    }

    [Fact]
    public void A_ninety_degree_gradient_runs_top_to_bottom_through_the_middle()
    {
        // Act
        var (start, end) = OrnamentLayout.GradientLine(new Size(100, 50), 90);

        // Assert
        Assert.Equal(50, start.X, 6);
        Assert.Equal(0, start.Y, 6);
        Assert.Equal(50, end.X, 6);
        Assert.Equal(50, end.Y, 6);
    }

    [Fact]
    public void An_inset_frame_is_drawn_inside_the_bounds_by_the_inset_on_every_side()
    {
        // Act
        var (offset, size) = OrnamentLayout.FrameArea(new Size(200, 100), 6);

        // Assert
        Assert.Equal(6, offset);
        Assert.Equal(new Size(188, 88), size);
    }

    [Fact]
    public void An_inset_larger_than_the_bounds_leaves_an_empty_frame_rather_than_a_negative_one()
    {
        // Act
        var (_, size) = OrnamentLayout.FrameArea(new Size(10, 8), 6);

        // Assert
        Assert.Equal(new Size(0, 0), size);
    }

    [Fact]
    public void A_negative_inset_is_treated_as_none()
    {
        // Act
        var (offset, size) = OrnamentLayout.FrameArea(new Size(200, 100), -4);

        // Assert
        Assert.Equal(0, offset);
        Assert.Equal(new Size(200, 100), size);
    }

    [Fact]
    public void A_gradient_over_a_shape_spans_that_shapes_rectangle_not_the_frame()
    {
        // Act: top-to-bottom over a 20x10 shape sitting at (100,50).
        var (start, end) = OrnamentLayout.GradientLine(new Rect(100, 50, 20, 10), 90);

        // Assert
        Assert.Equal(new Point(110, 50), start);
        Assert.Equal(new Point(110, 60), end);
    }

    [Fact]
    public void A_placed_shapes_gradient_is_carried_back_around_the_origin_not_the_shapes_centre()
    {
        // Avalonia applies a brush transform around TransformOrigin, which defaults to the centre of whatever the
        // brush fills. The inverse placement only undoes the placement around the origin, so a rotated motif's
        // gradient slid off the shape and it came out dark.
        var brush = new Avalonia.Media.LinearGradientBrush();
        var placement = Matrix.CreateRotation(Math.PI / 2) * Matrix.CreateTranslation(300, 120);

        OrnamentPainter.CarryBack(brush, placement);

        Assert.Equal(new RelativePoint(0, 0, RelativeUnit.Absolute), brush.TransformOrigin);
        placement.TryInvert(out var inverse);
        Assert.Equal(inverse, brush.Transform!.Value);
    }

    [Fact]
    public void A_shadow_is_an_offset_drop_shadow_in_its_colour_and_black_when_none_is_given()
    {
        // Arrange
        var coloured = new OrnamentStyle { Shadow = new OrnamentShadow(new OrnamentPaint(null, [Colors.Brown]), 8, 0.6, 3, 5) };
        var plain = new OrnamentStyle { Shadow = new OrnamentShadow(null, 8, 0.6, 3, 5) };

        // Act
        var effect = OrnamentPainter.BuildShadow(coloured, dark: true)!;
        var black = OrnamentPainter.BuildShadow(plain, dark: true)!;

        // Assert
        Assert.Equal((3.0, 5.0), (effect.OffsetX, effect.OffsetY));
        Assert.Equal(Colors.Brown, effect.Color);
        Assert.Equal(Colors.Black, black.Color);
    }
}
