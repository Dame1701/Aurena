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
    public PlaylistTracksView()
    {
        InitializeComponent();
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
#pragma warning disable CS0618
        if (e.Data.Contains(nameof(TrackItemViewModel)) ||
            e.Data.Contains("AlbumTrack"))
#pragma warning restore CS0618
        {
            e.DragEffects = DragDropEffects.Move;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDrop(object? sender, DragEventArgs e)
    {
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

            var position = e.GetPosition(target);
            var newTrackPosition = GetItemAtPosition(target, position) as TrackItemViewModel;

            playlistsEditorViewModel.MoveTrack(oldTrackPosition, newTrackPosition);
        }
        else
        {
            if (e.Data.Get("AlbumTrack") is not Track track)
            {
                return;
            }

            // Dropped onto another playlist or area - Add new track
            if (target.DataContext is not PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                return;
            }

            var position = e.GetPosition(target);
            var targetItem = GetItemAtPosition(target, position);

            if (targetItem is TrackItemViewModel targetTrackItemVm)
            {
                // Add the new track at the appropriate position
                playlistsEditorViewModel.AddTrack(
                    new PlaylistTrack(track),
                    playlistsEditorViewModel.PlaylistTracks.IndexOf(targetTrackItemVm));
            }
            else
            {
                // Add the track to the end if no target is found
                playlistsEditorViewModel.AddTrack(new PlaylistTrack(track));
            }
        }
#pragma warning restore CS0618
    }

    private static object? GetItemAtPosition(ListBox listBox, Point position)
    {
        var element = listBox.InputHitTest(position) as Control;
        return element?.DataContext;
    }
}