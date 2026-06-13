// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;

namespace Album.Plugin.Tracks;

internal enum SaveAlbumStage
{
    WritingMetadata,
    MovingFiles,
    UpdatingDatabase,
    RemovingOldFolder
}

internal interface ISaveAlbumProgressReporter
{
    void BeginStage(SaveAlbumStage stage);
    void CompleteStage(SaveAlbumStage stage);
    void FailStage(SaveAlbumStage stage, string error);
    void ReportMoveProgress(int current, int total, string fileName);
}

internal partial class SaveAlbumProgressDialog : WindowDialog, ISaveAlbumProgressReporter
{
    private volatile bool _stageFailed;

    public SaveAlbumProgressDialog()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => Close();
        SetPending(WritingMetadataStatus);
        SetPending(UpdatingDatabaseStatus);
    }

    void ISaveAlbumProgressReporter.BeginStage(SaveAlbumStage stage)
    {
        Dispatcher.UIThread.Post(() => SetRunning(GetStatusControl(stage)));
    }

    void ISaveAlbumProgressReporter.CompleteStage(SaveAlbumStage stage)
    {
        Dispatcher.UIThread.Post(() => SetDone(GetStatusControl(stage)));
    }

    void ISaveAlbumProgressReporter.FailStage(SaveAlbumStage stage, string error)
    {
        _stageFailed = true;
        Dispatcher.UIThread.Post(() =>
        {
            SetFailed(GetStatusControl(stage));
            ErrorText.Text = error;
            ErrorText.Foreground = Brushes.OrangeRed;
            ErrorText.IsVisible = true;
        });
    }

    void ISaveAlbumProgressReporter.ReportMoveProgress(int current, int total, string fileName)
    {
        Dispatcher.UIThread.Post(() =>
        {
            MoveProgressBar.Maximum = total;
            MoveProgressBar.Value = current;
        });
    }

    private void Configure(bool includesFolderMove)
    {
        if (!includesFolderMove)
        {
            return;
        }

        MovingFilesSection.IsVisible = true;
        RemovingOldFolderSection.IsVisible = true;
        MoveProgressBar.IsVisible = true;
        SetPending(MovingFilesStatus);
        SetPending(RemovingOldFolderStatus);
    }

    public static async Task ShowAsync(bool includesFolderMove, Func<ISaveAlbumProgressReporter, Task> work)
    {
        var dialog = new SaveAlbumProgressDialog();
        dialog.Configure(includesFolderMove);

        // Defer work until after the window has rendered so the user sees the initial
        // stage indicators before any updates arrive.
        var openedTcs = new TaskCompletionSource();
        dialog.Opened += (_, _) => openedTcs.TrySetResult();

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;

        Task showTask;
        if (owner is not null)
        {
            showTask = dialog.ShowDialog(owner);
        }
        else
        {
            var closedTcs = new TaskCompletionSource();
            dialog.Closed += (_, _) => closedTcs.TrySetResult();
            dialog.Show();
            showTask = closedTcs.Task;
        }

        await openedTcs.Task;

        // Yield until after the first render pass completes (Background priority is lower than
        // Render, so the dispatcher flushes all pending paint work before resuming here).
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);

        var workTask = work(dialog);
        _ = workTask.ContinueWith(t => Dispatcher.UIThread.Post(() =>
        {
            if (t.IsFaulted && !dialog._stageFailed)
            {
                dialog.ErrorText.Text = t.Exception?.InnerException?.Message ?? "An unexpected error occurred.";
                dialog.ErrorText.Foreground = Brushes.OrangeRed;
                dialog.ErrorText.IsVisible = true;
            }

            dialog.CloseButton.IsEnabled = true;
        }));

        await showTask;
        await workTask;
    }

    private TextBlock GetStatusControl(SaveAlbumStage stage)
    {
        return stage switch
        {
            SaveAlbumStage.WritingMetadata => WritingMetadataStatus,
            SaveAlbumStage.MovingFiles => MovingFilesStatus,
            SaveAlbumStage.UpdatingDatabase => UpdatingDatabaseStatus,
            SaveAlbumStage.RemovingOldFolder => RemovingOldFolderStatus,
            _ => throw new ArgumentOutOfRangeException(nameof(stage))
        };
    }

    private static void SetPending(TextBlock tb)
    {
        tb.Text = "○";
        tb.Foreground = Brushes.Gray;
    }

    private static void SetRunning(TextBlock tb)
    {
        tb.Text = "●";
        tb.Foreground = Brushes.CornflowerBlue;
    }

    private static void SetDone(TextBlock tb)
    {
        tb.Text = "✓";
        tb.Foreground = Brushes.MediumSeaGreen;
    }

    private static void SetFailed(TextBlock tb)
    {
        tb.Text = "✗";
        tb.Foreground = Brushes.OrangeRed;
    }
}