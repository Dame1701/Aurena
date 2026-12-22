// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;

namespace Aurena.Tests.Core;

public class ComputerPlatformAliasesTests
{
    [Theory]
    [InlineData("c64", ComputerPlatform.C64)]
    [InlineData("Commodore 64", ComputerPlatform.C64)]
    [InlineData("commodore", ComputerPlatform.C64)]
    [InlineData("speccy", ComputerPlatform.ZxSpectrum)]
    [InlineData("ZX Spectrum", ComputerPlatform.ZxSpectrum)]
    [InlineData("amstrad", ComputerPlatform.AmstradCpc)]
    [InlineData("CPC", ComputerPlatform.AmstradCpc)]
    [InlineData("CPC6128", ComputerPlatform.AmstradCpc)]
    [InlineData("amiga", ComputerPlatform.Amiga)]
    [InlineData("Amiga 1200", ComputerPlatform.Amiga)]
    [InlineData("CD32", ComputerPlatform.Amiga)]
    [InlineData("atari 800", ComputerPlatform.Atari800)]
    [InlineData("Atari", ComputerPlatform.Atari800)]
    [InlineData("atari 8-bit", ComputerPlatform.Atari800)]
    public void Resolves_a_spoken_name_to_its_platform(string spoken, ComputerPlatform expected)
    {
        Assert.True(ComputerPlatformAliases.TryResolve(spoken, out var platform));
        Assert.Equal(expected, platform);
    }

    [Fact]
    public void Resolves_a_name_embedded_in_a_phrase()
    {
        // The assistant may pass "the amstrad cpc" rather than a bare alias; substring-matches to the machine.
        Assert.True(ComputerPlatformAliases.TryResolve("the amstrad cpc", out var platform));
        Assert.Equal(ComputerPlatform.AmstradCpc, platform);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("nintendo")]
    public void Rejects_an_unknown_or_blank_name(string spoken)
    {
        Assert.False(ComputerPlatformAliases.TryResolve(spoken, out var platform));
        Assert.Equal(ComputerPlatform.Unknown, platform);
    }

    [Fact]
    public void Gives_a_display_name_for_each_platform()
    {
        Assert.Equal("Commodore 64", ComputerPlatformAliases.DisplayName(ComputerPlatform.C64));
        Assert.Equal("ZX Spectrum", ComputerPlatformAliases.DisplayName(ComputerPlatform.ZxSpectrum));
        Assert.Equal("Amstrad CPC", ComputerPlatformAliases.DisplayName(ComputerPlatform.AmstradCpc));
    }
}