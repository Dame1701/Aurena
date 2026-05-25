// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.Tracks;

public partial class TrackListView : ReactiveUserControl<TrackListViewModel>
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

            var spinTransform = new RotateTransform(0);
            AlbumScanningSpinner.RenderTransform = spinTransform;

            ViewModel.WhenAnyValue(x => x.IsFingerprintRunning)
                .Select(running => running
                    ? Observable.Interval(TimeSpan.FromMilliseconds(16)).ObserveOn(AvaloniaScheduler.Instance)
                    : Observable.Never<long>())
                .Switch()
                .Subscribe(_ => spinTransform.Angle = (spinTransform.Angle + 6.0) % 360.0)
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