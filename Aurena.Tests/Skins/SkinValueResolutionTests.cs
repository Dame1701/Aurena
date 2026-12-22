// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Skins;
using Avalonia.Media;

namespace Aurena.Tests.Skins;

public class SkinValueResolutionTests
{
    private static readonly Color Accent = Color.FromRgb(0xFF, 0x7A, 0x18);

    [Theory]
    [InlineData("accent")]
    [InlineData("Accent")]
    [InlineData("ACCENT")]
    public void Accent_label_resolves_to_the_live_accent(string value)
    {
        // Act
        var resolved = SkinService.TryResolveColour(value, Accent, out var color);

        // Assert
        Assert.True(resolved);
        Assert.Equal(Accent, color);
    }

    [Fact]
    public void Hex_value_is_parsed_independently_of_the_accent()
    {
        // Act
        var resolved = SkinService.TryResolveColour("#221812", Accent, out var color);

        // Assert
        Assert.True(resolved);
        Assert.Equal(Color.FromRgb(0x22, 0x18, 0x12), color);
    }

    [Theory]
    [InlineData("#GGGGGG")]
    [InlineData("not-a-colour")]
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_value_is_rejected(string? value)
    {
        // Act
        var resolved = SkinService.TryResolveColour(value, Accent, out _);

        // Assert
        Assert.False(resolved);
    }
}