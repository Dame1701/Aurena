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
    // The custom Amiga replayers report the Amiga. ".dw" (David Whittaker) is the format that first exposed
    // the gap: its agent shipped upstream but was never wired, so the scanner filtered the files out.
    [InlineData("theme.dw", ComputerPlatform.Amiga)]
    [InlineData("theme.bd", ComputerPlatform.Amiga)]
    [InlineData("theme.hip", ComputerPlatform.Amiga)]
    // ".fc" is claimed by both ASAP (Atari, no machine member) and the Amiga FutureComposer; a concrete
    // machine wins over Unknown, so it resolves to the Amiga.
    [InlineData("theme.fc", ComputerPlatform.Amiga)]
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
    // The custom Amiga replayers that ship with NostalgicPlayer must be advertised too, or the library scan
    // never offers those files to the agent in the first place — the David Whittaker (.dw) bug.
    [InlineData("dw")]
    [InlineData("dwold")]
    [InlineData("bd")]
    [InlineData("frd")]
    [InlineData("hip")]
    [InlineData("fc14")]
    [InlineData("sd1")]
    // A format that must be in the scannable extension set, or the library scan never offers those files
    // to the agent in the first place.
    public void Advertises_the_extensions_for_scanning(string extension)
    {
        Assert.Contains(extension, _registry.Extensions);
    }
}