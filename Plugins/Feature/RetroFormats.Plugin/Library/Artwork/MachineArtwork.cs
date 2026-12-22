// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;

namespace RetroFormats.Plugin.Library.Artwork;

// Maps a machine to its bundled tile artwork (avares path into this plugin's Assets/machines/ folder).
// One PNG per machine that a retro format can actually target; a machine with no artwork (Unknown, or a
// machine we don't yet illustrate) returns null so the caller falls back to the generic icon.
internal static class MachineArtwork
{
    private const string Root = "avares://RetroFormats.Plugin/Assets/machines/";

    // Kept in lock-step with the PNGs in Assets/machines/. A platform absent here has no tile art.
    public static string? AssetPathFor(ComputerPlatform platform) => platform switch
    {
        ComputerPlatform.C64 => Root + "c64.png",
        ComputerPlatform.ZxSpectrum => Root + "spectrum.png",
        ComputerPlatform.AmstradCpc => Root + "amstrad.png",
        ComputerPlatform.Amiga => Root + "amiga.png",
        ComputerPlatform.Atari800 => Root + "atari800.png",
        _ => null
    };

    public static bool HasArtwork(ComputerPlatform platform) => AssetPathFor(platform) is not null;
}