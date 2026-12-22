// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

        // Bring the playing (or searched) row into view as the shared presenter requests it.
        this.WhenActivated(d => ViewModel?.ScrollToItemIndex
            .Subscribe(index => Dispatcher.UIThread.Post(
                () => TrackListBox.ScrollIntoView(index), DispatcherPriority.Background))
            .DisposeWith(d));
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is RetroFileGroupHeaderViewModel);
        }
    }
}