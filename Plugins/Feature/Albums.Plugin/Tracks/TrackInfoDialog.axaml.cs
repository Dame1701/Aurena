// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.UI.Common;
using Avalonia.Interactivity;

namespace Albums.Plugin.Tracks;

internal partial class TrackInfoDialog : WindowDialog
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

    public static async Task ShowAsync(IAudioFileProbe probe, string trackName, string absoluteFilePath, TrackSidecar? sidecar,
        string albumName, string artistName)
    {
        var vm = new TrackInfoViewModel(trackName, absoluteFilePath, sidecar, albumName, artistName, probe);
        var dialog = new TrackInfoDialog(vm);

        await dialog.ShowModalAsync();
    }
}