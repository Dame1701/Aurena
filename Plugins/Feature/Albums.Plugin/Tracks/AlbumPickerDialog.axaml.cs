// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.UI.Common;

namespace Albums.Plugin.Tracks;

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

        await dialog.ShowModalAsync();

        return result;
    }
}