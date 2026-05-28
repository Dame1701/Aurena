// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Models;
using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace Album.Plugin.Tracks;

public partial class TrackInfoDialog : WindowDialog
{
    public TrackInfoDialog(TrackInfoViewModel vm)
    {
        InitializeComponent();
        DataContext = vm;
        CloseButton.Click += (_, _) => Close();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is TrackInfoViewModel vm)
        {
            _ = vm.StartInspectionAsync();
        }
    }

    public static async Task ShowAsync(TrackViewModel trackVm, string absoluteFilePath, TrackSidecar? sidecar, string albumName, string artistName)
    {
        var vm = new TrackInfoViewModel(trackVm, absoluteFilePath, sidecar, albumName, artistName);
        var dialog = new TrackInfoDialog(vm);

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
    }
}
