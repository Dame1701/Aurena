// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Album.Plugin.Tracks;

internal partial class WriteTagsProgressDialog : WindowDialog
{
    public WriteTagsProgressDialog()
    {
        InitializeComponent();
    }

    public static async Task ShowAsync(
        int total,
        Func<IProgress<(int Current, string TrackName)>, CancellationToken, Task> work)
    {
        var dialog = new WriteTagsProgressDialog();
        dialog.ProgressBar.Maximum = total;
        dialog.CounterText.Text = $"0 / {total}";

        var cts = new CancellationTokenSource();

        dialog.CancelButton.Click += (_, _) =>
        {
            cts.Cancel();
            dialog.Close();
        };

        var progress = new Progress<(int Current, string TrackName)>(p =>
        {
            dialog.ProgressBar.Value = p.Current;
            dialog.CurrentTrackText.Text = p.TrackName;
            dialog.CounterText.Text = $"{p.Current} / {total}";
        });

        var workTask = work(progress, cts.Token);
        _ = workTask.ContinueWith(_ => Dispatcher.UIThread.Post(() => dialog.Close()));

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

        await workTask;
        cts.Dispose();
    }
}