// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Playlists.Models;
using Aurena.UI.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveUI.Avalonia;

namespace Aurena.Playlists.Editor;

public partial class PlaylistTracksView : ReactiveUserControl<PlaylistsEditorViewModel>
{
    private TrackItemView? _currentDropTarget;

    public PlaylistTracksView()
    {
        InitializeComponent();
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var draggingTrack = e.DataTransfer.TryGetValue(PlaylistDragFormats.TrackItem) is not null ||
                            e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not null;

        // A track can only be dropped when an editable playlist is selected to receive it. With none
        // selected AddTrack would silently discard the drop, and a smart playlist's contents come from
        // its query — so in both cases show the "not allowed" cursor instead.
        if (!draggingTrack ||
            sender is not ListBox listBox ||
            listBox.DataContext is not PlaylistsEditorViewModel { IsSelectedPlaylistEditable: true })
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;

        if (e.DataTransfer.TryGetValue(PlaylistDragFormats.TrackItem) is null)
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

        if (sender is not ListBox target)
        {
            return;
        }

        if (target.DataContext is not PlaylistsEditorViewModel playlistsEditorViewModel)
        {
            return;
        }

        // Never mutate a smart playlist's tracks via drop — its contents are defined by its query.
        if (!playlistsEditorViewModel.IsSelectedPlaylistEditable)
        {
            return;
        }

        var source = e.DataTransfer.TryGetValue(DragFormats.Source);

        var isInternalReorder = source == target;
        if (isInternalReorder)
        {
            if (e.DataTransfer.TryGetValue(PlaylistDragFormats.TrackItem) is not TrackItemViewModel oldTrackPosition)
            {
                return;
            }

            var (itemView, insertBefore) = FindInsertionTarget(target, e);
            var newTrackPosition = itemView?.DataContext as TrackItemViewModel;

            playlistsEditorViewModel.MoveTrack(oldTrackPosition, newTrackPosition, insertBefore);
        }
        else
        {
            // Dropped from the album track list, search results, etc.
            if (e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not ITrack track)
            {
                return;
            }

            var (itemView, insertBefore) = FindInsertionTarget(target, e);
            var playlistTrack = new PlaylistTrack(track.SourceId, track.Id.ToString()) { ResolvedTrack = track };

            if (itemView?.DataContext is TrackItemViewModel targetTrackItemVm)
            {
                var baseIndex = playlistsEditorViewModel.PlaylistTracks.IndexOf(targetTrackItemVm);
                var insertIndex = insertBefore ? baseIndex : baseIndex + 1;
                playlistsEditorViewModel.AddTrack(playlistTrack, insertIndex);
            }
            else
            {
                playlistsEditorViewModel.AddTrack(playlistTrack);
            }
        }
    }

    private static (TrackItemView? view, bool insertBefore) FindInsertionTarget(ListBox listBox, DragEventArgs e)
    {
        var listBoxPos = e.GetPosition(listBox);
        var element = listBox.InputHitTest(listBoxPos) as Control;

        var current = element;
        while (current is not null && current is not TrackItemView)
        {
            current = current.Parent as Control;
        }

        if (current is not TrackItemView itemView)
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