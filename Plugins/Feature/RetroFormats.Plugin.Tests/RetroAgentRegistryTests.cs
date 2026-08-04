// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Platforms;
using RetroFormats.Plugin.Registry;

namespace RetroFormats.Plugin.Tests;

public class RetroAgentRegistryTests
{
    private readonly RetroAgentRegistry _registry = new();

    [Theory]
    [InlineData("theme.sid", ComputerPlatform.C64)]
    [InlineData("theme.mod", ComputerPlatform.Amiga)]
    [InlineData("theme.ahx", ComputerPlatform.Amiga)]
    // .ay is ambiguous by format (Spectrum vs CPC lives only in the replay code), so the format map defers
    // it to the scan-time AyMachineDetector by returning Unknown here.
    [InlineData("theme.ay", ComputerPlatform.Unknown)]
    // ASAP formats are the Atari 8-bit, but ComputerPlatform has no such member yet, so they stay Unknown.
    [InlineData("theme.sap", ComputerPlatform.Unknown)]
    [InlineData("theme.rmt", ComputerPlatform.Unknown)]
    [InlineData("notaudio.txt", ComputerPlatform.Unknown)]
    public void Maps_a_format_to_its_computer(string fileName, ComputerPlatform expected)
    {
        Assert.Equal(expected, _registry.PlatformForExtension(fileName));
    }

    [Theory]
    [InlineData("sap")]
    [InlineData("rmt")]
    [InlineData("tmc")]
    [InlineData("cmc")]
    // The ASAP formats must be in the scannable extension set, or the library scan never offers those files
    // to the agent in the first place.
    public void Advertises_the_asap_extensions_for_scanning(string extension)
    {
        Assert.Contains(extension, _registry.Extensions);
    }
}