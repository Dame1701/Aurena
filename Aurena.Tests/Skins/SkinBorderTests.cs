// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.Skins;

namespace Aurena.Tests.Skins;

public sealed class SkinBorderTests
{
    private static SkinDefinition Parse(string json) =>
        JsonSerializer.Deserialize(json, SkinJsonContext.Default.SkinDefinition)!;

    [Fact]
    public void Every_new_border_field_parses()
    {
        // Arrange
        const string json = """
            {"border": {
              "thickness": 2,
              "stroke": {"dark": "#112233", "angle": 0},
              "fill": {"light": "accent"},
              "cornerFill": "M 0,0 L 4,0 L 0,4 Z",
              "edgeFill": "M -2,0 L 2,0 L 0,3 Z",
              "accentFill": "M 1,1 L 2,1 L 2,2 Z",
              "corners": {"topRight": {"line": "M 0,0 L 5,0", "fill": "M 0,0 L 5,0 L 0,5 Z"}},
              "pattern": {"line": "M 0,0 L 4,0", "fill": "M 0,0 L 4,0 L 2,3 Z", "size": 4, "spacing": 2},
              "glow": {"colour": {"dark": "#FF00FF"}, "radius": 12, "opacity": 0.5},
              "image": {"source": "a.png", "sourceLight": "b.png", "slice": [1, 2, 3, 4], "edges": "repeat", "scale": 2, "fillCentre": true}
            }}
            """;

        // Act
        var border = Parse(json).Border!;

        // Assert
        Assert.Equal(2, border.Thickness);
        Assert.Equal(["#112233"], border.Stroke!.Dark);
        Assert.Null(border.Stroke.Light);
        Assert.Equal(0, border.Stroke.Angle);
        Assert.Equal(["accent"], border.Fill!.Light);
        Assert.Equal("M 0,0 L 4,0 L 0,4 Z", border.CornerFill);
        Assert.Equal("M -2,0 L 2,0 L 0,3 Z", border.EdgeFill);
        Assert.Equal("M 1,1 L 2,1 L 2,2 Z", border.AccentFill);
        Assert.Equal("M 0,0 L 5,0", border.Corners!.TopRight!.Line);
        Assert.Equal("M 0,0 L 5,0 L 0,5 Z", border.Corners.TopRight.Fill);
        Assert.Null(border.Corners.TopLeft);
        Assert.Equal(4, border.Pattern!.Size);
        Assert.Equal(2, border.Pattern.Spacing);
        Assert.Equal("M 0,0 L 4,0", border.Pattern.Line);
        Assert.Equal(["#FF00FF"], border.Glow!.Colour!.Dark);
        Assert.Equal(12, border.Glow.Radius);
        Assert.Equal(0.5, border.Glow.Opacity);
        Assert.Equal("a.png", border.Image!.Source);
        Assert.Equal("b.png", border.Image.SourceLight);
        Assert.Equal([1, 2, 3, 4], border.Image.Slice);
        Assert.Equal("repeat", border.Image.Edges);
        Assert.Equal(2, border.Image.Scale);
        Assert.True(border.Image.FillCentre);
    }

    [Fact]
    public void A_brush_variant_is_a_string_or_an_array_of_stops()
    {
        // Arrange
        const string json = """{"border": {"stroke": {"light": "#FFFFFF", "dark": ["#000000", "accent", "#FF0000"]}}}""";

        // Act
        var stroke = Parse(json).Border!.Stroke!;

        // Assert
        Assert.Equal(["#FFFFFF"], stroke.Light);
        Assert.Equal(["#000000", "accent", "#FF0000"], stroke.Dark);
        Assert.Null(stroke.Angle);
    }

    [Theory]
    [InlineData("8", new double[] { 8, 8, 8, 8 })]
    [InlineData("[8]", new double[] { 8, 8, 8, 8 })]
    [InlineData("[1, 2]", new double[] { 1, 2, 1, 2 })]
    [InlineData("[1, 2, 3, 4]", new double[] { 1, 2, 3, 4 })]
    public void An_image_slice_accepts_the_css_style_shorthands(string slice, double[] expected)
    {
        // Act
        var image = Parse("""{"border": {"image": {"source": "a.png", "slice": SLICE }}}""".Replace("SLICE", slice)).Border!.Image!;

        // Assert
        Assert.Equal(expected, image.Slice);
    }

    [Fact]
    public void Per_panel_borders_parse_each_panel()
    {
        // Arrange
        const string json = """
            {"border": {"thickness": 1},
             "borders": {"editor": {"thickness": 3}, "tabs": {"glow": {"radius": 4}}, "transport": {"gap": 2}}}
            """;

        // Act
        var definition = Parse(json);

        // Assert
        Assert.Equal(3, definition.Borders!.Editor!.Thickness);
        Assert.Equal(4, definition.Borders.Tabs!.Glow!.Radius);
        Assert.Equal(2, definition.Borders.Transport!.Gap);
    }

    [Fact]
    public void An_existing_border_block_parses_with_nothing_new_set()
    {
        // Arrange: Phosphor's border block as shipped before frames v2.
        const string json = """
            {"border": {
              "corner": "M 16,0 L 6,0 L 6,2 L 4,2 L 4,4 L 2,4 L 2,6 L 0,6 L 0,16",
              "cornerSize": 16,
              "edge": "M -18,0 L 18,0 M -10,6 L -7,6 L -7,9 L -10,9 Z",
              "edgeSize": 36,
              "gap": 3,
              "accent": "M 9,9 L 12,9 L 12,12 L 9,12 Z",
              "padding": 7
            }}
            """;

        // Act
        var definition = Parse(json);
        var border = definition.Border!;

        // Assert
        Assert.Equal(16, border.CornerSize);
        Assert.Equal(3, border.Gap);
        Assert.Equal(7, border.Padding);
        Assert.Null(definition.Borders);
        Assert.Null(border.Thickness);
        Assert.Null(border.Stroke);
        Assert.Null(border.Fill);
        Assert.Null(border.CornerFill);
        Assert.Null(border.Corners);
        Assert.Null(border.Pattern);
        Assert.Null(border.Glow);
        Assert.Null(border.Image);
    }

    [Fact]
    public void A_panel_field_overrides_the_shared_border()
    {
        // Arrange
        var shared = new SkinBorder { Thickness = 1, Gap = 4 };
        var panel = new SkinBorder { Thickness = 3 };

        // Act
        var effective = SkinBorder.Layer(panel, shared)!;

        // Assert
        Assert.Equal(3, effective.Thickness);
    }

    [Fact]
    public void A_field_the_panel_leaves_out_falls_back_to_the_shared_border()
    {
        // Arrange
        var shared = new SkinBorder { Thickness = 1, Gap = 4, Corner = "M 0,0" };
        var panel = new SkinBorder { Thickness = 3 };

        // Act
        var effective = SkinBorder.Layer(panel, shared)!;

        // Assert
        Assert.Equal(4, effective.Gap);
        Assert.Equal("M 0,0", effective.Corner);
    }

    [Fact]
    public void Nested_objects_fall_back_whole_not_field_by_field()
    {
        // Arrange
        var shared = new SkinBorder { Glow = new SkinBorderGlow { Radius = 10, Opacity = 0.4 } };
        var overriding = new SkinBorder { Glow = new SkinBorderGlow { Radius = 2 } };
        var silent = new SkinBorder();

        // Act
        var replaced = SkinBorder.Layer(overriding, shared)!;
        var inherited = SkinBorder.Layer(silent, shared)!;

        // Assert
        Assert.Equal(2, replaced.Glow!.Radius);
        Assert.Null(replaced.Glow.Opacity);
        Assert.Same(shared.Glow, inherited.Glow);
    }

    [Fact]
    public void Without_a_shared_border_the_panel_border_stands_alone()
    {
        // Arrange
        var panel = new SkinBorder { Gap = 2 };

        // Act / Assert
        Assert.Same(panel, SkinBorder.Layer(panel, null));
        Assert.Null(SkinBorder.Layer(null, null));
    }

    [Fact]
    public void A_panel_without_an_entry_uses_the_shared_border()
    {
        // Arrange
        var shared = new SkinBorder { Gap = 2 };

        // Act / Assert
        Assert.Same(shared, SkinBorder.Layer(null, shared));
    }

    [Fact]
    public void A_field_written_as_null_removes_it_for_that_panel()
    {
        // Arrange
        const string json = """
            {"border": {"pattern": {"line": "M 0,0 L 4,0", "size": 4}, "glow": {"radius": 6}, "gap": 3},
             "borders": {"tabs": {"pattern": null}}}
            """;
        var definition = Parse(json);

        // Act
        var tabs = SkinBorder.Layer(definition.Borders!.Tabs, definition.Border)!;

        // Assert
        Assert.Null(tabs.Pattern);
        Assert.NotNull(tabs.Glow);
        Assert.Equal(3, tabs.Gap);
    }

    [Fact]
    public void A_field_left_out_keeps_the_shared_value_where_a_sibling_panel_nulls_it()
    {
        // Arrange
        const string json = """
            {"border": {"pattern": {"line": "M 0,0 L 4,0", "size": 4}},
             "borders": {"tabs": {"pattern": null}, "editor": {"gap": 1}}}
            """;
        var definition = Parse(json);

        // Act
        var editor = SkinBorder.Layer(definition.Borders!.Editor, definition.Border)!;

        // Assert
        Assert.NotNull(editor.Pattern);
    }

    [Fact]
    public void An_explicit_null_matches_the_field_name_case_insensitively()
    {
        // Arrange
        const string json = """
            {"border": {"cornerFill": "M 0,0 L 4,0 L 0,4 Z"}, "borders": {"transport": {"CornerFill": null}}}
            """;
        var definition = Parse(json);

        // Act
        var transport = SkinBorder.Layer(definition.Borders!.Transport, definition.Border)!;

        // Assert
        Assert.Null(transport.CornerFill);
    }

    [Fact]
    public void A_null_panel_entry_falls_back_to_the_shared_border_as_a_whole()
    {
        // Arrange
        const string json = """{"border": {"gap": 2}, "borders": {"editor": null}}""";
        var definition = Parse(json);

        // Act
        var editor = SkinBorder.Layer(definition.Borders!.Editor, definition.Border);

        // Assert
        Assert.Same(definition.Border, editor);
    }

    [Fact]
    public void A_panel_inset_overrides_the_shared_one_and_an_absent_one_falls_back()
    {
        // Arrange
        var skin = Parse("""{"border": {"inset": 6}, "borders": {"transport": {"inset": 2}}}""");

        // Act
        var transport = SkinBorder.Layer(skin.Borders!.Transport, skin.Border)!;
        var editor = SkinBorder.Layer(skin.Borders.Editor, skin.Border)!;

        // Assert
        Assert.Equal(2, transport.Inset);
        Assert.Equal(6, editor.Inset);
    }

    [Fact]
    public void A_panel_can_turn_the_outline_back_on_when_the_shared_border_turns_it_off()
    {
        // Arrange
        var skin = Parse("""{"border": {"outline": false}, "borders": {"tabs": {"outline": true}}}""");

        // Act
        var tabs = SkinBorder.Layer(skin.Borders!.Tabs, skin.Border)!;
        var editor = SkinBorder.Layer(skin.Borders.Editor, skin.Border)!;

        // Assert
        Assert.True(tabs.Outline);
        Assert.False(editor.Outline);
    }

    [Fact]
    public void A_brush_can_ask_for_its_gradient_per_shape()
    {
        // Act
        var fill = Parse("""{"border": {"fill": {"dark": ["#FFFFFF", "#000000"], "space": "shape"}}}""").Border!.Fill!;

        // Assert
        Assert.Equal("shape", fill.Space);
    }

    [Fact]
    public void A_shadow_parses_and_a_panel_can_turn_it_off()
    {
        // Arrange
        var skin = Parse("""{"border": {"shadow": {"radius": 9, "opacity": 0.5, "x": 3, "y": 6}}, "borders": {"transport": {"shadow": null}}}""");

        // Act
        var tabs = SkinBorder.Layer(skin.Borders!.Tabs, skin.Border)!;
        var transport = SkinBorder.Layer(skin.Borders.Transport, skin.Border)!;

        // Assert
        Assert.Equal(6, tabs.Shadow!.Y);
        Assert.Null(transport.Shadow);
    }
}
