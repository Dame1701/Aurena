// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Platforms;

// Turns a user's spoken machine name into a canonical ComputerPlatform, and back into a display name.
// The one piece the retro tagger and the assistant filter must agree on: a user says "Speccy" / "CPC" /
// "Commodore 64" and we resolve it to the same platform the scanner stamped on the track.
public static class ComputerPlatformAliases
{
    // Aliases are matched lowercased. Kept deliberately non-overlapping across platforms so a single word
    // resolves unambiguously (e.g. "commodore" is a C64 cue, "amiga" its own).
    private static readonly (ComputerPlatform Platform, string[] Aliases)[] Table =
    [
        (ComputerPlatform.C64,
            ["c64", "commodore 64", "commodore", "c128", "commodore 128", "cbm", "sid"]),
        (ComputerPlatform.ZxSpectrum,
            ["zx spectrum", "spectrum", "speccy", "sinclair", "zx"]),
        (ComputerPlatform.AmstradCpc,
            ["amstrad cpc", "amstrad plus", "amstrad", "cpc6128", "cpc664", "cpc464", "cpc"]),
        (ComputerPlatform.Amiga,
        [
            "amiga",
            "amiga 500",
            "amiga 600",
            "amiga 1000",
            "amiga 1200",
            "amiga 1500",
            "amiga 2000",
            "amiga 3000",
            "amiga 4000",
            "cd32",
            "cdtv"
        ]),
        (ComputerPlatform.AtariSt,
            ["atari st", "atari"]),
        (ComputerPlatform.Pc,
            ["pc", "dos", "ms-dos"])
    ];

    // Resolves a spoken machine name to a platform. Tries an exact (whole-string) alias match first, then
    // falls back to substring containment ("the amstrad cpc" contains "amstrad") — exact-first so a longer,
    // more specific phrase isn't stolen by a shorter alias it happens to contain.
    public static bool TryResolve(string spoken, out ComputerPlatform platform)
    {
        platform = ComputerPlatform.Unknown;
        if (string.IsNullOrWhiteSpace(spoken))
        {
            return false;
        }

        var text = spoken.Trim().ToLowerInvariant();

        foreach (var (candidate, aliases) in Table)
        {
            if (Array.Exists(aliases, alias => alias == text))
            {
                platform = candidate;
                return true;
            }
        }

        foreach (var (candidate, aliases) in Table)
        {
            if (Array.Exists(aliases, text.Contains))
            {
                platform = candidate;
                return true;
            }
        }

        return false;
    }

    public static string DisplayName(ComputerPlatform platform) => platform switch
    {
        ComputerPlatform.C64 => "Commodore 64",
        ComputerPlatform.ZxSpectrum => "ZX Spectrum",
        ComputerPlatform.AmstradCpc => "Amstrad CPC",
        ComputerPlatform.Amiga => "Amiga",
        ComputerPlatform.AtariSt => "Atari ST",
        ComputerPlatform.Pc => "PC",
        _ => "Unknown"
    };

    // A short, one-word-where-possible machine label for a compact badge (e.g. the retro track-list
    // pill). Deliberately terser than DisplayName — "Amstrad" not "Amstrad CPC" — so it reads at a
    // glance beside a track name.
    public static string ShortName(ComputerPlatform platform) => platform switch
    {
        ComputerPlatform.C64 => "C64",
        ComputerPlatform.ZxSpectrum => "Spectrum",
        ComputerPlatform.AmstradCpc => "Amstrad",
        ComputerPlatform.Amiga => "Amiga",
        ComputerPlatform.AtariSt => "Atari ST",
        ComputerPlatform.Pc => "PC",
        _ => "Unknown"
    };
}