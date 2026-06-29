// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Album.Plugin.Tools.DurationFix;

internal partial class FixDurationsDialog : WindowDialog
{
    public FixDurationsDialog()
    {
        InitializeComponent();
    }

    public static async Task ShowAsync(
        FixDurationsViewModel vm,
        Func<IProgress<DurationFixProgress>, CancellationToken, Task<DurationFixResult>> run)
    {
        var dialog = new FixDurationsDialog
        {
            DataContext = vm
        };

        vm.CloseCommand.Subscribe(_ => dialog.Close());

        // Start work in background before showing the dialog so it's running while the
        // dialog is open. Progress callbacks dispatch back to the UI thread.
        _ = Task.Run(async () =>
        {
            var progress = new Progress<DurationFixProgress>(p => Dispatcher.UIThread.Post(() =>
            {
                vm.ProcessedCount = p.Current;
                vm.TotalCount = p.Total;
                vm.CurrentTrackName = p.TrackName;
            }));

            var result = await run(progress, vm.CancellationToken);

            Dispatcher.UIThread.Post(() => vm.Complete(result.Fixed, result.Unchanged, result.Failed));
        });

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
    }
}