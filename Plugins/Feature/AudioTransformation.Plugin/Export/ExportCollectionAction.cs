// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding;
using Aurena.Core.Models;
using Aurena.UI;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     Contributes "Export…" to every collection's context menu (docs/workflow-engine-plan.md §17.6). This is
///     the <b>only</b> way export is reachable: no collection plugin names it, and removing this plugin removes
///     the entry along with the CD ripper, exactly as §17.4 settled.
/// </summary>
internal sealed class ExportCollectionAction(
    ICollectionExportService exportService,
    IEncodingProfileService encodingProfileService) : ICollectionContextAction
{
    public string Label => "Export…";

    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.Export;

    // Anything with tracks can be exported, and the collection arriving here is typically track-less — the
    // grid holds summaries. Whether there is actually a file behind each track is settled in the dialog,
    // which states the shortfall rather than hiding the entry and leaving the user no explanation.
    public bool CanExecute(TrackCollection collection) => true;

    public async Task ExecuteAsync(CollectionContextInfo context)
    {
        var exportable = exportService.ExportableTracks(context.Collection, context.SelectedTrackIds);
        var policy = exportService.PolicyFor(context.Collection, exportable);
        var profiles = await encodingProfileService.GetAllAsync();

        // The total the dialog counts against is the selection when there is one, so "12 of 14" describes what
        // the user picked rather than measuring their 14 chosen tracks against a 200-track collection.
        var total = context.SelectedTrackIds is { Count: > 0 } selection
            ? selection.Count
            : context.Collection.OrderedTracks.Count;

        var options = await ExportCollectionDialog.ShowAsync(
            context.Collection.Name,
            exportable,
            total,
            profiles,
            encodingProfileService.FileExtensionFor,
            context.ItemNoun,
            context.Attribution,
            allowsKeepOriginalFormat: policy.AllowsKeepOriginalFormat,
            blockingReason: policy.BlockingReason);

        if (options is null)
        {
            return;
        }

        await exportService.ExportAsync(context.Collection, options, context.SelectedTrackIds);
    }
}
