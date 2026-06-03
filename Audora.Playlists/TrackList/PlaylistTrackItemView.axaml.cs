// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using Audora.UI.Input;
using Audora.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;

namespace Audora.Playlists.TrackList;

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

        var item = new DataTransferItem();
        item.Set(DragFormats.Source, parentListBox);
        item.Set(PlaylistDragFormats.PlaylistTrackItem, draggedItem);
        var data = new DataTransfer();
        data.Add(item);

        await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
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