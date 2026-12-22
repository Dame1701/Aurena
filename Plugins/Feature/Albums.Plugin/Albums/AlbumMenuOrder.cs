// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Albums;

// Where each of the album menu's own entries sits among the entries other plugins contribute (ascending; a
// separator falls where Order / 100 changes). Contributed actions pick their own numbers; these are the
// album's, so the menu in the view and the grid item agree without repeating literals.
internal static class AlbumMenuOrder
{
    // An app-wide collection action (e.g. Export) has no album order of its own, so the album gives these a
    // slot that leads the menu above its own items.
    internal const int CollectionActions = 10;
    internal const int GetArtwork = 20;
    internal const int ImportArtwork = 30;
    internal const int Rescan = 50;
    internal const int AnalyseLoudness = 60;
    internal const int Locate = 100;
}
