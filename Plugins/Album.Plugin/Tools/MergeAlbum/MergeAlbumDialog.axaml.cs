// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace Album.Plugin.Tools.MergeAlbum;

public partial class MergeAlbumDialog : Window
{
    public MergeAlbumDialog()
    {
        InitializeComponent();
    }

    public static async Task<bool> ShowAsync(MergeAlbumViewModel vm)
    {
        var dialog = new MergeAlbumDialog { DataContext = vm };

        vm.ConfirmCommand.Subscribe(_ => dialog.Close());
        vm.CancelCommand.Subscribe(_ => dialog.Close());

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;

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

        return vm.Confirmed;
    }
}
