// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

// A source of global-search results — albums, retro, later subscribed podcast episodes. Each searchable
// plugin contributes one, discovered by the host; a plugin's absence simply removes its results, never
// correctness. A provider only finds matches through its own fast, local index and returns them unranked —
// the host merges and ranks across all providers with the one shared ranker, so no provider sorts or scores
// across sources itself.
public interface IGlobalSearchProvider
{
    // Finds this provider's matches for the query. Returns an empty list for a blank query or no matches.
    // Must stay fast — local index only, never a network call — because the host fans out to every provider
    // on each keystroke.
    Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(string query, CancellationToken cancellationToken);
}