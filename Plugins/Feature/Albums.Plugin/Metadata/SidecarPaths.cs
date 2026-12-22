// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Albums.Plugin.Metadata;

/// <summary>
///     Where a track's and an album's sidecar live: in a metadata sub-folder beside the audio, named after
///     the file they describe. The single definition of that layout — the reader/writer, the rename that
///     moves a sidecar with its track, the merge that rewrites them and the delete that removes them all
///     derive their paths here, so the layout is stated once.
/// </summary>
internal static class SidecarPaths
{
    /// <summary>The metadata store beside the media in <paramref name="directoryPath" />.</summary>
    public static string StoreIn(string directoryPath)
        => Path.Combine(directoryPath, FileTypes.MetadataStoreName);

    /// <summary>The sidecar describing one track, in the store beside it.</summary>
    public static string ForTrack(string trackFilePath)
        => Path.Combine(
            StoreIn(Path.GetDirectoryName(trackFilePath) ?? string.Empty),
            $"{Path.GetFileName(trackFilePath)}.json");

    /// <summary>The album-level sidecar, in the store inside the album's own folder.</summary>
    public static string ForAlbum(string albumDirectoryPath)
        => Path.Combine(StoreIn(albumDirectoryPath), "album.json");
}
