// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using Aurena.Core.Abstractions;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     The shared export dialog (docs/workflow-engine-plan.md §12.6) — one dialog for albums, playlists and
///     podcasts. Public because every collection-owning plugin shows it. It returns the user's choice and
///     nothing more; building and submitting the workflow belongs to the caller.
/// </summary>
internal partial class ExportCollectionDialog : WindowDialog
{
    public ExportCollectionDialog()
    {
        InitializeComponent();
    }

    /// <summary>Shows the dialog and returns the chosen options plus surviving tracks, or null if cancelled.</summary>
    public static async Task<ExportDialogResult?> ShowAsync(
        string collectionName,
        IReadOnlyList<ITrack> exportableTracks,
        int totalItemCount,
        IReadOnlyList<EncodingProfileItem> profiles,
        Func<EncodingProfileItem, string> fileExtensionFor,
        string itemNoun = "track",
        string? attribution = null,
        bool allowsKeepOriginalFormat = true,
        string? blockingReason = null,
        string? initialDestination = null)
    {
        var vm = new ExportCollectionDialogViewModel(
            collectionName, exportableTracks, totalItemCount, profiles, fileExtensionFor, itemNoun, attribution,
            allowsKeepOriginalFormat: allowsKeepOriginalFormat, blockingReason: blockingReason,
            initialDestination: initialDestination);
        var dialog = new ExportCollectionDialog
        {
            DataContext = vm
        };

        ExportDialogResult? result = null;

        vm.BrowseRequestedAsync += () => dialog.BrowseForDestinationAsync(vm);
        vm.SubmitCommand.Subscribe(_ =>
        {
            result = new ExportDialogResult(vm.ToOptions(), vm.RemainingTrackIds);
            dialog.Close();
        });
        vm.CancelCommand.Subscribe(_ => dialog.Close());

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is not null)
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            var tcs = new TaskCompletionSource();
            dialog.Closed += (_, _) => tcs.TrySetResult();
            dialog.Show();
            await tcs.Task;
        }

        return result;
    }

    /// <summary>
    ///     Picking a folder needs a <c>TopLevel</c>, which only the view has — the same view-owns-the-picker
    ///     split <c>RetroSettingsEditorView</c> uses. Cancelling the picker leaves the current choice alone
    ///     rather than clearing it.
    /// </summary>
    private async Task BrowseForDestinationAsync(ExportCollectionDialogViewModel vm)
    {
        // A Window is itself the TopLevel, so there is no lookup to do and no null case to handle.
        // Reopen where they last chose, so picking a second destination on the same drive isn't a fresh hunt.
        var start = string.IsNullOrWhiteSpace(vm.DestinationPath)
            ? null
            : await StorageProvider.TryGetFolderFromPathAsync(vm.DestinationPath);

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose the export destination",
            AllowMultiple = false,
            SuggestedStartLocation = start
        });

        if (folders.Count >= 1)
        {
            vm.ApplyBrowsedPath(folders[0].Path.LocalPath);
        }
    }
}