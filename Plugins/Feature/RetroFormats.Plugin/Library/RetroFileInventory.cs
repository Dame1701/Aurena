// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;

namespace RetroFormats.Plugin.Library;

/// <summary>
///     Everything on disk a retro collection owns: the module files behind its subsongs. Several subsongs
///     share one file (a SID holds all its tunes), so the paths are de-duplicated — what the delete hands
///     <see cref="IFolderContentRemover" /> as "ours". A collection writes no sidecars and no cover: its tile
///     artwork is drawn from the machines it targets, so nothing else of its own sits in the folder.
/// </summary>
internal static class RetroFileInventory
{
    public static IReadOnlyList<string> OwnedPaths(
        IEnumerable<ITrack> tracks, IMediaPoolService mediaPoolService)
        => [.. tracks.Select(mediaPoolService.ResolvePath).Distinct(StringComparer.OrdinalIgnoreCase)];
}
