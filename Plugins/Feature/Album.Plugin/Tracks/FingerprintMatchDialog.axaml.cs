// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Album.Plugin.Tracks;

internal partial class FingerprintMatchDialog : WindowDialog
{
    public FingerprintMatchDialog()
    {
        InitializeComponent();
    }

    internal static async Task<bool> ShowAsync(FingerprintMatchDialogViewModel vm)
    {
        var confirmed = false;
        var dialog = new FingerprintMatchDialog
        {
            DataContext = vm
        };

        vm.ConfirmCommand.Subscribe(_ =>
        {
            confirmed = true;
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

        return confirmed;
    }
}