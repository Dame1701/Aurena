// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     What the user chose in the export dialog (docs/workflow-engine-plan.md §12.6). The dialog decides
///     nothing beyond this record; internal because export is this plugin's, end to end (§17.4).
/// </summary>
/// <param name="DestinationRoot">The folder the user picked, already verified writable by the dialog.</param>
/// <param name="ProfileId">
///     The encoding profile to transcode to, or <c>null</c> for "keep original format" — which is what selects
///     the copy path over the encode path when the workflow is built.
/// </param>
/// <param name="CreateCollectionSubfolder">
///     Whether to place the files in a subfolder named after the collection rather than loose in the
///     destination. On by default: exporting two albums to one folder otherwise interleaves them.
/// </param>
/// <param name="WritePlaylistFile">
///     Whether to also write an <c>.m3u8</c> playlist beside the exported files — the portable manifest another
///     music player reads to open the collection as one list, with relative paths so the folder travels intact.
///     Defaults false so a caller that predates the option is unaffected; the dialog turns it on.
/// </param>
/// <param name="BundleAsZip">
///     Whether to also bundle the exported files (media plus any playlist) into a single <c>.zip</c> beside the
///     loose output — a transport convenience for handing the export over as one file, not a playable format.
///     Defaults false; the dialog offers it unticked.
/// </param>
internal sealed record ExportCollectionOptions(
    string DestinationRoot,
    Guid? ProfileId,
    bool CreateCollectionSubfolder,
    bool WritePlaylistFile = false,
    bool BundleAsZip = false)
{
    /// <summary>
    ///     The folder the files land in: the chosen root, or a subfolder of it named after the collection. Asked by
    ///     the dialog's preview and by the export alike, so the two cannot disagree.
    /// </summary>
    public string DestinationFor(string collectionName) =>
        CreateCollectionSubfolder
            ? Path.Combine(DestinationRoot, FileUtilities.SanitizeFileName(collectionName))
            : DestinationRoot;
}