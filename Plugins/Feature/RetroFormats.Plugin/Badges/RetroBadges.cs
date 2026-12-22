// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Aurena.Extensibility;

namespace RetroFormats.Plugin.Badges;

// The one place the retro plugin mints its MediaBadges, so the badge a track row shows, the badge a search
// result carries and the badge the catalogue registers are all built the same way — a filter key can never
// drift between them. Retro rows carry two badges: the chiptune format (or BEEPER) and, when known, the
// source machine (".ay" reads the same for an Amstrad tune and a Spectrum one).
internal static class RetroBadges
{
    // The collection-kind badge for a retro-collection hit — a collection has no single file format.
    internal static readonly MediaBadge RetroKind =
        new()
        {
            Key = "retro",
            Label = "Retro",
            Category = BadgeCategory.Kind
        };

    // A pure Spectrum beeper tune is a .ay file that doesn't use the AY chip, so it reads "BEEPER" rather than
    // the misleading "AY". Its own FileFormat badge, keyed distinctly so a filter can pick beeper tunes out.
    internal static readonly MediaBadge Beeper =
        new()
        {
            Key = "beeper",
            Label = "BEEPER",
            Category = BadgeCategory.FileFormat
        };

    // The file-format badge for a bare extension (no dot), the form the supported-extensions set carries.
    internal static MediaBadge FromExtension(string extension)
        => new()
        {
            Key = extension.ToLowerInvariant(),
            Label = extension.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };

    // The format badge from a subsong's already-computed format label ("SID" / "AY" / "BEEPER").
    internal static MediaBadge Format(string formatLabel)
        => string.Equals(formatLabel, Beeper.Label, StringComparison.OrdinalIgnoreCase)
            ? Beeper
            : FromExtension(formatLabel);

    // The platform badge for a subsong, or null when the machine is unknown (the row and search hide it then).
    internal static MediaBadge? Platform(ComputerPlatform platform)
        => platform == ComputerPlatform.Unknown
            ? null
            : new MediaBadge
            {
                Key = platform.ToString().ToLowerInvariant(),
                Label = ComputerPlatformAliases.ShortName(platform).ToUpperInvariant(),
                Category = BadgeCategory.Platform
            };
}