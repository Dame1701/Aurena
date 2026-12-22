// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Playlists.Plugin.SmartPlaylists;

internal partial class SmartPlaylistDialog : WindowDialog
{
    public SmartPlaylistDialog()
    {
        InitializeComponent();
    }

    // Shows the editor as a modal dialog and returns true if the user saved. Loads the (optional)
    // existing definition before showing so the form is populated when it opens.
    public static async Task<bool> ShowAsync(SmartPlaylistEditorViewModel vm)
    {
        var dialog = new SmartPlaylistDialog
        {
            DataContext = vm
        };
        vm.CloseRequested = () => dialog.Close();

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

        return vm.Saved;
    }
}