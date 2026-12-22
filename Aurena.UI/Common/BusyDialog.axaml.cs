// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Aurena.UI.Common;

/// <summary>
///     A modal "working…" dialog: an indeterminate spinner and a one-line message, shown while a short piece
///     of async work runs and closed the moment it finishes. Used to cover the brief delay when a contributed
///     collection action hydrates its collection — a playlist resolves every row through its owning source
///     before it can be exported (docs/workflow-engine-plan.md §12.6).
/// </summary>
internal sealed partial class BusyDialog : WindowDialog
{
    public BusyDialog() : this("Working…")
    {
    }

    public BusyDialog(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
    }

    /// <summary>
    ///     Runs <paramref name="work" />, showing this dialog over the main window only if the work is still
    ///     going after <paramref name="showAfterMs" /> — so fast work (an album's repo read) never flashes a
    ///     dialog, while a slow resolve (a large playlist) gets one. The dialog closes as soon as the work
    ///     completes; the work's result (or exception) is returned to the caller unchanged.
    /// </summary>
    public static async Task<T> RunAsync<T>(string message, Func<Task<T>> work, int showAfterMs = 150)
    {
        var workTask = work();

        // Don't flash a dialog for work that finishes almost immediately.
        if (await Task.WhenAny(workTask, Task.Delay(showAfterMs)) == workTask)
        {
            return await workTask;
        }

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;
        if (owner is null)
        {
            // No window to parent to (design-time / headless): just let the work finish.
            return await workTask;
        }

        var dialog = new BusyDialog(message);
        var closed = false;

        void CloseOnce()
        {
            if (closed)
            {
                return;
            }

            closed = true;
            dialog.Close();
        }

        // The work may finish between the delay above and the window opening; closing then would race the
        // open, so close on Opened if it is already done, and otherwise when it completes.
        dialog.Opened += (_, _) =>
        {
            if (workTask.IsCompleted)
            {
                CloseOnce();
            }
        };
        _ = workTask.ContinueWith(_ => Dispatcher.UIThread.Post(CloseOnce), TaskScheduler.Default);

        await dialog.ShowDialog(owner);
        return await workTask;
    }
}