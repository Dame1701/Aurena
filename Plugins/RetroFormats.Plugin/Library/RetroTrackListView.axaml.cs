// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Library;

internal partial class RetroTrackListView : ReactiveUserControl<RetroTrackListViewModel>
{
    public RetroTrackListView()
    {
        InitializeComponent();
    }

    private static void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is RetroFileGroupHeaderViewModel);
        }
    }
}