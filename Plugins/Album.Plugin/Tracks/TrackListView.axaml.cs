// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Audora.UI.Reactive;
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

    private static void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is DiscGroupHeaderViewModel);
        }
    }
}