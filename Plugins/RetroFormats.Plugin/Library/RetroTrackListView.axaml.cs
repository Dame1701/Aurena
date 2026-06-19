// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Library;

internal partial class RetroTrackListView : ReactiveUserControl<RetroTrackListViewModel>
{
    public RetroTrackListView()
    {
        InitializeComponent();

        // Bring the selected row (the playing track, or a track opened via search) into view —
        // selection alone leaves a match further down the list scrolled off-screen.
        this.WhenActivated(d =>
        {
            if (ViewModel is null)
            {
                return;
            }

            ViewModel.WhenAnyValue(x => x.SelectedItemIndex)
                .Subscribe(index =>
                {
                    if (index >= 0)
                    {
                        Dispatcher.UIThread.Post(
                            () => TrackListBox.ScrollIntoView(index),
                            DispatcherPriority.Background);
                    }
                })
                .DisposeWith(d);
        });
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is RetroFileGroupHeaderViewModel);
        }
    }
}