// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Aurena.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Tracks;

internal partial class TrackListView : ReactiveUserControl<TrackListViewModel>
{
    public TrackListView()
    {
        InitializeComponent();
        TrackListBox.ContainerPrepared += OnContainerPrepared;

        // Bring the playing (or searched) row into view as the shared presenter requests it.
        this.WhenActivated(d => ViewModel?.ScrollToItemIndex
            .Subscribe(index => Dispatcher.UIThread.Post(
                () => TrackListBox.ScrollIntoView(index), DispatcherPriority.Background))
            .DisposeWith(d));
    }

    private static void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is DiscGroupHeaderViewModel);
        }
    }
}