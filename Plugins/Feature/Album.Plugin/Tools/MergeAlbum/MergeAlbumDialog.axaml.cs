// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Album.Plugin.Tools.MergeAlbum;

internal partial class MergeAlbumDialog : WindowDialog
{
    public MergeAlbumDialog()
    {
        InitializeComponent();
    }

    public static async Task<string?> ShowAsync(
        MergeAlbumViewModel vm,
        Func<MergeAlbumViewModel, IProgress<MergeProgressReport>, Task<string>> runMerge)
    {
        var dialog = new MergeAlbumDialog
        {
            DataContext = vm
        };
        string? result = null;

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
                catch
                {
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

        return result;
    }
}