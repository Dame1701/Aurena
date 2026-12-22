// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Scan;

// Maps a scanned module file's reconciliation outcome to the single found-list row it contributes.
internal static class RetroScanFoundRow
{
    // One row per module <b>file</b> — not per subsong, and not per collection: a brand-new file reads as
    // Added, a pre-existing file the scan changed as Updated, and a file nothing changed in contributes no
    // row (a clean re-scan stays silent). The row is named by the module (its embedded title, or its file
    // name) over its collection, and points at the file itself — matching the album scanner's per-file rows.
    public static MediaScanItemFoundEvent? For(
        MediaLibraryId source,
        MediaPoolId poolId,
        string moduleName,
        string collectionName,
        string relativePath,
        bool fileExisted,
        bool fileChanged)
    {
        if (!fileChanged)
        {
            return null;
        }

        var status = fileExisted ? MediaScanItemStatus.Updated : MediaScanItemStatus.Added;
        return new MediaScanItemFoundEvent(source, poolId, moduleName, collectionName, relativePath, status);
    }

    // A module the scan could not read — no player recognised it, or the agent failed to load/initialise — as
    // an amber Warning found-list row. It is a non-fatal skip (the rest of the scan is unaffected), so it warns
    // rather than reads as a failure. Named by the file (there is no embedded title when it never loaded) with
    // the short reason in the subtitle, so a file that silently produced no track is visible in the hub instead
    // of only in the log.
    public static MediaScanItemFoundEvent Warning(
        MediaLibraryId source,
        MediaPoolId poolId,
        string fileName,
        string reason,
        string relativePath)
        => new(source, poolId, fileName, reason, relativePath, MediaScanItemStatus.Warning);
}