// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
    // .psg is a dump of AY register writes, with no replay code to detect a machine from. The extension
    // carries the fallback for dumps that don't declare one — the Spectrum, whose clock they play at; the
    // scanner overrides it per file for one that does declare a machine (PsgMachineDetector).
    [InlineData("theme.psg", ComputerPlatform.ZxSpectrum)]
    // ASAP formats are the Atari 8-bit (POKEY); the registry stamps them with the Atari 800.
    [InlineData("theme.sap", ComputerPlatform.Atari800)]
    [InlineData("theme.rmt", ComputerPlatform.Atari800)]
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
    [InlineData("psg")]
    // A format that must be in the scannable extension set, or the library scan never offers those files
    // to the agent in the first place.
    public void Advertises_the_extensions_for_scanning(string extension)
    {
        Assert.Contains(extension, _registry.Extensions);
    }
}