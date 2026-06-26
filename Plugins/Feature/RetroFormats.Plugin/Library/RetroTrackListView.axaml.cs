// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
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

        // Bring a row into view: the selected row (the playing track, or a track opened via search),
        // and — separately — the playing row as playback advances. The latter can't ride the selection
        // binding because a track change clears the selection, so it comes through ScrollToListIndex.
        this.WhenActivated(d =>
        {
            if (ViewModel is null)
            {
                return;
            }

            ViewModel.WhenAnyValue(x => x.SelectedItemIndex)
                .Where(index => index >= 0)
                .Subscribe(ScrollIntoView)
                .DisposeWith(d);

            ViewModel.ScrollToListIndex
                .Subscribe(ScrollIntoView)
                .DisposeWith(d);
        });
    }

    private void ScrollIntoView(int index)
        => Dispatcher.UIThread.Post(() => TrackListBox.ScrollIntoView(index), DispatcherPriority.Background);

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is RetroFileGroupHeaderViewModel);
        }
    }
}