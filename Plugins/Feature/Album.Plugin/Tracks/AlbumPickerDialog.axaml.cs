// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Album.Plugin.Tracks;

internal partial class AlbumPickerDialog : WindowDialog
{
    public AlbumPickerDialog()
    {
        InitializeComponent();
    }

    internal static async Task<ReleaseCandidate?> ShowAsync(
        IReadOnlyList<ReleaseCandidate> releases,
        string currentName, string currentArtist, string currentYear)
    {
        var vm = new AlbumPickerDialogViewModel(releases, currentName, currentArtist, currentYear);
        var dialog = new AlbumPickerDialog
        {
            DataContext = vm
        };
        ReleaseCandidate? result = null;

        vm.ConfirmCommand.Subscribe(_ =>
        {
            result = vm.SelectedCandidate;
            dialog.Close();
        });
        vm.CancelCommand.Subscribe(_ => dialog.Close());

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

        return result;
    }
}