// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using Aurena.Core.MessageBus;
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
    IEncodingProfileService encodingProfileService,
    ExportSettings settings,
    IMemoryMessageBus messageBus) : ICollectionContextAction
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

        var result = await ExportCollectionDialog.ShowAsync(
            context.Collection.Name,
            exportable,
            total,
            profiles,
            encodingProfileService.FileExtensionFor,
            context.ItemNoun,
            context.Attribution,
            policy.AllowsKeepOriginalFormat,
            policy.BlockingReason,
            // Open where the last export landed — re-exporting to the same drive is the common case.
            settings.LastDestinationFolder);

        if (result is null)
        {
            return;
        }

        // Remember the destination for next time: update the live singleton so a second export this session
        // pre-fills too, and publish so it is written back for the next launch.
        settings.LastDestinationFolder = result.Options.DestinationRoot;
        messageBus.Publish(new ExportSettingsChangedEvent(result.Options.DestinationRoot));

        // The dialog's surviving rows are the export — the user may have pruned some in the list — so those ids
        // narrow it, not the original selection the dialog opened with.
        await exportService.ExportAsync(context.Collection, result.Options, result.TrackIds);
    }
}