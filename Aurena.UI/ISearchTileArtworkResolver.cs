// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI;

// Turns a global-search collection id into a cache-backed artwork handle for its grid tile. A plugin whose
// collections carry cached cover art (albums) contributes one, discovered by the host; the host asks each in
// turn and the first to claim the id supplies the tile's artwork. A plugin's absence simply drops its
// resolver, so those tiles fall back to the placeholder backing — search itself never breaks. Returns null
// for an id this resolver doesn't own (leaving it for another resolver), or one it owns but has no art for.
public interface ISearchTileArtworkResolver
{
    AlbumIdAndService? Resolve(Guid collectionId);
}