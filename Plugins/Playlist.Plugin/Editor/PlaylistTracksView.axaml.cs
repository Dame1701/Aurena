// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.ReactiveUI;
using Playlist.Plugin.Models;

namespace Playlist.Plugin.Editor;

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
#pragma warning disable CS0618
        if (!e.Data.Contains(nameof(TrackItemViewModel)) && !e.Data.Contains("AlbumTrack"))
#pragma warning restore CS0618
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;

        if (sender is not ListBox listBox)
        {
            return;
        }

#pragma warning disable CS0618
        if (!e.Data.Contains(nameof(TrackItemViewModel)))
#pragma warning restore CS0618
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

#pragma warning disable CS0618
        if (e.Data.Get("Source") is not ListBox source || sender is not ListBox target)
        {
            return;
        }

        if (source == target)
        {
            if (e.Data.Get(nameof(TrackItemViewModel)) is not TrackItemViewModel oldTrackPosition)
            {
                return;
            }

            if (target.DataContext is not PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                return;
            }

            var (itemView, insertBefore) = FindInsertionTarget(target, e);
            var newTrackPosition = itemView?.DataContext as TrackItemViewModel;

            playlistsEditorViewModel.MoveTrack(oldTrackPosition, newTrackPosition, insertBefore);
        }
        else
        {
            if (e.Data.Get("AlbumTrack") is not Track track)
            {
                return;
            }

            if (target.DataContext is not PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                return;
            }

            var (itemView, insertBefore) = FindInsertionTarget(target, e);

            if (itemView?.DataContext is TrackItemViewModel targetTrackItemVm)
            {
                var baseIndex = playlistsEditorViewModel.PlaylistTracks.IndexOf(targetTrackItemVm);
                var insertIndex = insertBefore ? baseIndex : baseIndex + 1;
                playlistsEditorViewModel.AddTrack(new PlaylistTrack(track), insertIndex);
            }
            else
            {
                playlistsEditorViewModel.AddTrack(new PlaylistTrack(track));
            }
        }
#pragma warning restore CS0618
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