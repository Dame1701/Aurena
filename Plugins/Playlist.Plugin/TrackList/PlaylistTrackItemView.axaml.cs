// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;
using Avalonia.VisualTree;
using ReactiveUI;
using Serilog;

namespace Playlist.Plugin.TrackList;

public partial class PlaylistTrackItemView : ReactiveUserControl<PlaylistTrackItemViewModel>
{
    public PlaylistTrackItemView()
    {
        InitializeComponent();

        this.WhenActivated(disposables =>
        {
            Observable
                .FromEventPattern<PointerPressedEventArgs>(
                    h => PointerPressed += h,
                    h => PointerPressed -= h)
                .SelectMany(e => Observable.FromAsync(() => HandlePointerPressedAsync(e.Sender, e.EventArgs)))
                .Subscribe(_ => { }, ex => Log.Logger.Warning(ex, "Drag-and-drop failed in PlaylistTrackItemView"))
                .DisposeWith(disposables);
        });
    }

    private async Task HandlePointerPressedAsync(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not UserControl userControl)
        {
            return;
        }

        var parentListBox = userControl.FindAncestorOfType<ListBox>();

        if (parentListBox is null || userControl.DataContext is not PlaylistTrackItemViewModel draggedItem)
        {
            return;
        }

#pragma warning disable CS0618
        var data = new DataObject();
        data.Set("Source", parentListBox);
        data.Set(nameof(PlaylistTrackItemViewModel), draggedItem);

        await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
#pragma warning restore CS0618
    }

    public void ShowDropBefore()
    {
        DropBeforeIndicator.IsVisible = true;
        DropAfterIndicator.IsVisible = false;
    }

    public void ShowDropAfter()
    {
        DropBeforeIndicator.IsVisible = false;
        DropAfterIndicator.IsVisible = true;
    }

    public void ClearDropIndicator()
    {
        DropBeforeIndicator.IsVisible = false;
        DropAfterIndicator.IsVisible = false;
    }
}