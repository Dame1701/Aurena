// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
}
