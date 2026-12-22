// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Aurena.UI.Editors.Settings;

// Confirms a destructive restore before it is staged, and lets the user choose whether to restart immediately.
// Code-behind only (no view-model): the dialog carries a single boolean answer, so named controls are simpler
// than a whole VM. Mirrors ExportCollectionDialog's owner-resolution.
internal partial class RestoreConfirmDialog : WindowDialog
{
    private readonly CheckBox _restartNow;
    private RestoreConfirmResult? _result;

    public RestoreConfirmDialog()
    {
        InitializeComponent();

        _restartNow = this.GetControl<CheckBox>("RestartNowCheck");
        this.GetControl<Button>("RestoreButton").Click += (_, _) =>
        {
            _result = new RestoreConfirmResult(_restartNow.IsChecked ?? false);
            Close();
        };
        this.GetControl<Button>("CancelButton").Click += (_, _) => Close();
    }

    // Returns the user's choice, or null if they cancelled.
    public static async Task<RestoreConfirmResult?> ShowAsync(string backupFileName)
    {
        var dialog = new RestoreConfirmDialog();
        dialog.GetControl<TextBlock>("FileNameText").Text = backupFileName;

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is not null)
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            var closed = new TaskCompletionSource();
            dialog.Closed += (_, _) => closed.TrySetResult();
            dialog.Show();
            await closed.Task;
        }

        return dialog._result;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);
}

internal sealed record RestoreConfirmResult(bool RestartNow);