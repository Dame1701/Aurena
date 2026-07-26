// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
internal sealed record ExportCollectionOptions(
    string DestinationRoot,
    Guid? ProfileId,
    bool CreateCollectionSubfolder);
