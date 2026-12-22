// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Podcast.Plugin.Podcasts;

internal partial class ChangeMediaPoolDialog : WindowDialog
{
    public ChangeMediaPoolDialog()
    {
        InitializeComponent();
    }

    internal static async Task<MediaPoolId?> ShowAsync(
        IReadOnlyList<MediaPoolItem> pools,
        MediaPoolId? current)
    {
        var vm = new ChangeMediaPoolDialogViewModel(pools, current);
        var dialog = new ChangeMediaPoolDialog
        {
            DataContext = vm
        };
        MediaPoolId? result = null;

        vm.ConfirmCommand.Subscribe(_ =>
        {
            result = vm.SelectedPoolId;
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