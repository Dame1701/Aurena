// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.MediaLibrary;

namespace Albums.Plugin.MediaScan;

// Whether an album's on-disk folder carries the media-scan exclusion marker (a podcast download area, a
// working cache inside a media pool). Album-processing sweeps that enumerate the database rather than walking
// the disk — the artwork sweep and the deep-loudness pass — must skip these just as the file scan does, so a
// stale album a past scan created before the folder was excluded (or before this run's scan prunes it) is
// never re-fetched or re-measured. Resolves the album directory exactly as the pool would (FileUtilities), so
// an album at the pool root (empty DirectoryPath) is judged against the pool root itself.
internal static class AlbumFolderExclusion
{
    public static bool IsInExcludedFolder(string poolRootPath, string albumDirectoryPath)
        => MediaScanExclusion.IsExcluded(FileUtilities.ToAbsolutePath(poolRootPath, albumDirectoryPath));
}
