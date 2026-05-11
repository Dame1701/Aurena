// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Album.Plugin.UI.Tracks;

public partial class TrackListView : ReactiveUserControl<TrackListViewModel>
{
    public TrackListView()
    {
        InitializeComponent();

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
}
