// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.MediaLibrary;

/// <summary>
///     The album ordering vocabulary shared by every consumer that orders the album library: the desktop
///     grid (a persisted user preference), the repository's DB query, and the embedded Subsonic server.
///     Direction is orthogonal — callers pair this with a <c>descending</c> flag. Filtering/sampling
///     concerns (by genre, random) are deliberately not members; they are distinct operations, not sorts.
/// </summary>
public enum AlbumSortMode
{
    Album,
    Artist,
    Year,
    DateAdded
}