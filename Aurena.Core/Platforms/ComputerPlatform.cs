// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Platforms;

// The retro machine a track targets. A cross-assembly contract: RetroFormats tags its tracks with it
// (one machine per file, denormalised onto each subsong), it rides on the RemoteSearchResult DTO, and the
// assistant resolves a user's spoken word ("Speccy", "CPC") to it via ComputerPlatformAliases so
// "play HydroFool on the Amstrad" can pick the right version. Start with what our formats actually
// produce; extend as further formats/machines are added.
public enum ComputerPlatform
{
    Unknown,
    C64,
    ZxSpectrum,
    AmstradCpc,
    Amiga,
    Atari800
}