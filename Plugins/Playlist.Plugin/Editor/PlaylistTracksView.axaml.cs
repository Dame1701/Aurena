// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Playlist.Plugin.Models;

namespace Playlist.Plugin.Editor;

public partial class PlaylistTracksView : UserControl
{
    public PlaylistTracksView()
    {
        InitializeComponent();
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains(nameof(TrackItemViewModel)) ||
            e.Data.Contains(nameof(TrackViewModel)))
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

            if (target.DataContext is PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                var position = e.GetPosition(target);
                var newTrackPosition = GetItemAtPosition(target, position) as TrackItemViewModel;
                
                playlistsEditorViewModel.MoveTrack(oldTrackPosition, newTrackPosition);
            }
        }
        else
        {
            if (e.Data.Get(nameof(TrackViewModel)) is not TrackViewModel trackVm)
            {
                return;
            }

            // Dropped onto another playlist or area - Add new track
            if (target.DataContext is PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                var position = e.GetPosition(target);
                var targetItem = GetItemAtPosition(target, position);

                if (targetItem is TrackItemViewModel targetTrackItemVm)
                {
                    // Insert the new track at the appropriate position
                    playlistsEditorViewModel.PlaylistTracks.Insert(
                        playlistsEditorViewModel.PlaylistTracks.IndexOf(targetTrackItemVm),
                        new TrackItemViewModel(new PlaylistTrack(trackVm.Track)));
                }
                else
                {
                    // Add the track to the end if no target is found
                    playlistsEditorViewModel.PlaylistTracks.Add(
                        new TrackItemViewModel(new PlaylistTrack(trackVm.Track)));
                }
            }
        }
    }

    private static object? GetItemAtPosition(ListBox listBox, Point position)
    {
        var element = listBox.InputHitTest(position) as Control;
        return element?.DataContext;
    }
}