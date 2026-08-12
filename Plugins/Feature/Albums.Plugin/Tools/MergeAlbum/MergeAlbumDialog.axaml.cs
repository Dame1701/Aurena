// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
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
        Func<MergeAlbumViewModel, IProgress<MergeProgressReport>, Task<string>> runMerge,
        ILogger logger)
    {
        var dialog = new MergeAlbumDialog
        {
            DataContext = vm
        };
        string? result = null;
        Exception? failure = null;

        vm.ConfirmCommand.Subscribe(unit =>
        {
            vm.StartMerge();
            _ = Task.Run(async () =>
            {
                var progress = new Progress<MergeProgressReport>(p =>
                    Dispatcher.UIThread.Post(() => vm.UpdateProgress(p.Current, p.Total, p.TrackName)));

                try
                {
                    result = await runMerge(vm, progress);
                }
                catch (Exception ex)
                {
                    // Capture, don't swallow: the merge dialog closes either way, but a failure must be
                    // logged and surfaced to the user (below) rather than looking identical to a cancel.
                    failure = ex;
                    logger.LogError(ex, "Album merge failed");
                }

                Dispatcher.UIThread.Post(() => dialog.Close());
            });
        });

        vm.CancelCommand.Subscribe(_ => dialog.Close());

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;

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

        var resolution = MergeResolution.Resolve(result, failure);
        if (resolution.ShouldShowError && owner is not null)
        {
            await MessageDialog.ShowAsync(owner, resolution.ErrorTitle!, resolution.ErrorMessage!,
                DialogSeverity.Error);
        }

        return resolution.NewDirectory;
    }
}