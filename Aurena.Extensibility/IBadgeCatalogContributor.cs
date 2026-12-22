// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

// A plugin's declaration of the badges it can emit — the file formats it plays, the platforms it recognises,
// its collection Kind. The host discovers every contributor and aggregates them into the IBadgeRegistry, so
// the whole cross-plugin badge vocabulary is known without scanning the library. A plugin's absence simply
// drops its badges from the catalogue (and from any filter), never breaks correctness. A plugin's file types
// are the plugin's to declare, so a contributor carries no behaviour — just the list it owns.
public interface IBadgeCatalogContributor
{
    // The badges this plugin can produce. Read once at startup, so it must be stable — the same Keys every
    // run — or a persisted filter selection would lose meaning across launches.
    IReadOnlyList<MediaBadge> KnownBadges { get; }
}