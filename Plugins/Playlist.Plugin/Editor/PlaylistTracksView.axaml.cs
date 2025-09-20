// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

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
        if (!e.Data.Contains(nameof(TrackViewModel)))
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDrop(object? sender, DragEventArgs e)
    {
        var source = e.Data.Get("Source") as ListBox;
        var target = sender as ListBox;
        var trackVm = e.Data.Get(nameof(TrackViewModel)) as TrackViewModel;

        if (source is null || target is null || trackVm is null)
        {
            return;
        }

        if (source == target)
        {
            // Dropped onto self - Reorder items in the ViewModel
            if (target.DataContext is PlaylistsEditorViewModel playlistsEditorViewModel)
            {
                var position = e.GetPosition(target);
                var targetItem = GetItemAtPosition(target, position);

                if (targetItem is TrackViewModel targetTrackVm && targetTrackVm != trackVm)
                {
                    playlistsEditorViewModel.ReorderTrack(trackVm, targetTrackVm);
                }
                else
                {
                    playlistsEditorViewModel.ReorderTrack(trackVm);
                }
            }
        }
        else
        {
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