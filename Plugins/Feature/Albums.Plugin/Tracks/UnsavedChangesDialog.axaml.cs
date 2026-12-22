// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;

namespace Albums.Plugin.Tracks;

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

        await dialog.ShowModalAsync();

        return dialog._confirmed;
    }
}