// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables.Fluent;
using Aurena.Core.Abstractions;
using Aurena.UI.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Playlists.Plugin.Shared;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.TrackList;

public partial class PlaylistTrackListView : ReactiveUserControl<PlaylistTrackListViewModel>
{
    private PlaylistTrackItemView? _currentDropTarget;

    public PlaylistTrackListView()
    {
        InitializeComponent();

        // Bring the playing (or searched) row into view as the shared presenter requests it.
        this.WhenActivated(d => ViewModel?.ScrollToItemIndex
            .Subscribe(index => Dispatcher.UIThread.Post(
                () => TrackListBox.ScrollIntoView(index), DispatcherPriority.Background))
            .DisposeWith(d));
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox || DataContext is not PlaylistTrackListViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Return or Key.Enter:
                vm.CommitRenamePlaylistCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CancelRenamePlaylistCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox && DataContext is PlaylistTrackListViewModel { IsRenamingPlaylist: true } vm)
        {
            vm.CommitRenamePlaylistCommand.Execute(null);
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var hasTrackReorder = e.DataTransfer.TryGetValue(PlaylistDragFormats.PlaylistTrackItem) is not null;
        var hasAlbumTrack = e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not null;

        if (!hasTrackReorder && !hasAlbumTrack)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;

        if (hasAlbumTrack)
        {
            return;
        }

        if (sender is not ListBox listBox)
        {
            return;
        }

        var (itemView, insertBefore) = FindInsertionTarget(listBox, e);

        if (_currentDropTarget != itemView)
        {
            _currentDropTarget?.ClearDropIndicator();
            _currentDropTarget = itemView;
        }

        if (itemView is not null)
        {
            if (insertBefore)
            {
                itemView.ShowDropBefore();
            }
            else
            {
                itemView.ShowDropAfter();
            }
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        _currentDropTarget?.ClearDropIndicator();
        _currentDropTarget = null;
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDrop(object? sender, DragEventArgs e)
    {
        _currentDropTarget?.ClearDropIndicator();
        _currentDropTarget = null;

        if (sender is not ListBox target || target.DataContext is not PlaylistTrackListViewModel vm)
        {
            return;
        }

        if (TryAppendExternalTrack(vm, e))
        {
            return;
        }

        ReorderWithinPlaylist(target, vm, e);
    }

    private static bool TryAppendExternalTrack(PlaylistTrackListViewModel vm, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not ITrack droppedTrack)
        {
            return false;
        }

        vm.AddTrack(droppedTrack);
        return true;
    }

    private static void ReorderWithinPlaylist(ListBox target, PlaylistTrackListViewModel vm, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(DragFormats.Source) is not ListBox source || source != target)
        {
            return;
        }

        if (e.DataTransfer.TryGetValue(PlaylistDragFormats.PlaylistTrackItem) is not PlaylistTrackItemViewModel oldItem)
        {
            return;
        }

        var (itemView, insertBefore) = FindInsertionTarget(target, e);
        var newItem = itemView?.DataContext as PlaylistTrackItemViewModel;

        vm.MoveTrack(oldItem, newItem, insertBefore);
    }

    private static (PlaylistTrackItemView? view, bool insertBefore) FindInsertionTarget(ListBox listBox,
        DragEventArgs e)
    {
        var listBoxPos = e.GetPosition(listBox);
        var element = listBox.InputHitTest(listBoxPos) as Control;

        var current = element;
        while (current is not null && current is not PlaylistTrackItemView)
        {
            current = current.Parent as Control;
        }

        if (current is not PlaylistTrackItemView itemView)
        {
            return (null, false);
        }

        var itemOrigin = itemView.TranslatePoint(new Point(0, 0), listBox);
        if (!itemOrigin.HasValue)
        {
            return (itemView, true);
        }

        var relY = listBoxPos.Y - itemOrigin.Value.Y;
        var insertBefore = relY < itemView.Bounds.Height / 2;
        return (itemView, insertBefore);
    }
}