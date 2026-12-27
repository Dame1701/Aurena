// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Skins;
using Aurena.Skins;

namespace Aurena.Tests.Skins;

// A dialog is a transparent window (so it can cast its own shadow), so whatever a skin gives it must come out
// opaque or the desktop shows through the dialog.
public sealed class DialogSurfaceTests
{
    [Fact]
    public void A_plain_dialog_colour_ignores_opacity()
    {
        // Arrange
        var dialog = new SkinSurface
        {
            Colour = new SkinSurfaceColour { Dark = "#101010" },
            Opacity = new SkinSurfaceOpacity { Dark = 0.5 }
        };

        // Act
        var opaque = SkinApplier.OpaqueDialogSurface(dialog, null);

        // Assert
        Assert.Null(opaque.Opacity);
        Assert.Equal("#101010", opaque.Colour!.Dark);
    }

    [Fact]
    public void A_dialog_image_keeps_its_opacity_as_the_strength_over_a_solid_colour()
    {
        // Arrange
        var dialog = new SkinSurface
        {
            Image = "textures/back.png",
            Colour = new SkinSurfaceColour { Dark = "#101010" },
            Opacity = new SkinSurfaceOpacity { Dark = 0.4 }
        };

        // Act
        var opaque = SkinApplier.OpaqueDialogSurface(dialog, null);

        // Assert
        Assert.Equal("textures/back.png", opaque.Image);
        Assert.Equal(0.4, opaque.Opacity!.Dark);
        Assert.Equal("#101010", opaque.Colour!.Dark);
    }

    [Fact]
    public void A_dialog_image_without_a_colour_is_laid_over_the_skins_panel_colour()
    {
        // Arrange
        var dialog = new SkinSurface { Image = "textures/back.png" };
        var colours = new SkinColours
        {
            Dark = new Dictionary<string, string> { ["PanelBackgroundBrush"] = "#202020", ["MainWindowBackgroundBrush"] = "#000000" }
        };

        // Act
        var opaque = SkinApplier.OpaqueDialogSurface(dialog, colours);

        // Assert
        Assert.Equal("#202020", opaque.Colour!.Dark);
    }

    [Fact]
    public void A_variant_the_skin_does_not_style_gets_no_fallback_colour()
    {
        // A fallback in a variant the skin leaves alone would wrongly mark a dark-only skin as light-capable.
        var dialog = new SkinSurface { Image = "textures/back.png" };
        var colours = new SkinColours { Dark = new Dictionary<string, string> { ["PanelBackgroundBrush"] = "#202020" } };

        var opaque = SkinApplier.OpaqueDialogSurface(dialog, colours);

        Assert.Null(opaque.Colour!.Light);
    }
}
