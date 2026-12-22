// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace Albums.Plugin.Tools.MergeAlbum;

internal partial class MergeAlbumDialog : WindowDialog
{
    public MergeAlbumDialog()
    {
        InitializeComponent();
    }

    public static async Task<string?> ShowAsync(
        MergeAlbumViewModel vm,
        Func<MergeRequest, IProgress<MergeProgressReport>, Task<string>> runMerge,
        ILogger logger)
    {
        var dialog = new MergeAlbumDialog
        {
            DataContext = vm
        };
        string? result = null;
        Exception? failure = null;
        var mergeFinished = false;

        // The copy keeps running if the window goes away, and the result would be lost with it: the merged
        // folder would never be announced. Closing waits for the worker, which closes the dialog itself.
        dialog.Closing += (_, e) => e.Cancel = vm.IsMerging && !mergeFinished;

        vm.ConfirmCommand.Subscribe(unit =>
        {
            vm.StartMerge();
            var request = vm.ToRequest();
            _ = Task.Run(async () =>
            {
                var progress = new Progress<MergeProgressReport>(p =>
                    Dispatcher.UIThread.Post(() => vm.UpdateProgress(p.Current, p.Total, p.TrackName)));

                try
                {
                    result = await runMerge(request, progress);
                }
                catch (Exception ex)
                {
                    // Capture, don't swallow: the merge dialog closes either way, but a failure must be
                    // logged and surfaced to the user (below) rather than looking identical to a cancel.
                    failure = ex;
                    logger.LogError(ex, "Album merge failed");
                }

                Dispatcher.UIThread.Post(() =>
                {
                    mergeFinished = true;
                    dialog.Close();
                });
            });
        });

        vm.CancelCommand.Subscribe(_ => dialog.Close());

        await dialog.ShowModalAsync();

        var resolution = MergeResolution.Resolve(result, failure);
        if (resolution.ShouldShowError && MainWindow is { } owner)
        {
            await MessageDialog.ShowAsync(owner, resolution.ErrorTitle!, resolution.ErrorMessage!,
                DialogSeverity.Error);
        }

        return resolution.NewDirectory;
    }
}