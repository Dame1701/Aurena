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
    [InlineData("notaudio.txt", ComputerPlatform.Unknown)]
    public void Maps_a_format_to_its_computer(string fileName, ComputerPlatform expected)
    {
        Assert.Equal(expected, _registry.PlatformForExtension(fileName));
    }
}
