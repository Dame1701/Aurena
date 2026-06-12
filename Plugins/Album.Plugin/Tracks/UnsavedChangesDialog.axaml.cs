// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Album.Plugin.Tracks;

internal partial class UnsavedChangesDialog : WindowDialog
{
    private bool _confirmed;

    public UnsavedChangesDialog()
    {
        InitializeComponent();
        StayButton.Click += (_, _) => Close();
        LeaveButton.Click += (_, _) =>
        {
            _confirmed = true;
            Close();
        };
    }

    public static async Task<bool> ShowAsync()
    {
        var dialog = new UnsavedChangesDialog();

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

        return dialog._confirmed;
    }
}