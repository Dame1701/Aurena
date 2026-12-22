// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Aurena.Extensibility;
using RetroFormats.Plugin.Registry;

namespace RetroFormats.Plugin.Badges;

// Declares the badges the retro plugin can emit: one FileFormat badge per agent-supported extension (drawn
// from the same RetroAgentRegistry the scanner uses, so the catalogue never drifts from what actually plays),
// the BEEPER format, a Platform badge per known source machine, and the "Retro" collection Kind. The host
// aggregates this into the IBadgeRegistry; the plugin's absence simply drops these from the vocabulary.
internal sealed class RetroBadgeContributor(RetroAgentRegistry registry) : IBadgeCatalogContributor
{
    public IReadOnlyList<MediaBadge> KnownBadges { get; } =
    [
        .. registry.Extensions.Select(RetroBadges.FromExtension),
        RetroBadges.Beeper,
        .. Enum.GetValues<ComputerPlatform>()
            .Where(platform => platform != ComputerPlatform.Unknown)
            .Select(platform => RetroBadges.Platform(platform)!),
        RetroBadges.RetroKind
    ];
}