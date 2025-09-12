// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels.Common;
using Audora.ViewModels.Editors;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.Controls.Editors;

public partial class PlaylistTrackListEditorView : UserControl
{
    public PlaylistTrackListEditorView()
    {
        InitializeComponent();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (!e.Data.Contains(nameof(TrackViewModel)))
        {
            e.DragEffects = DragDropEffects.None;
        }
    }
    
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

                if (targetItem is TrackViewModel targetTrackVm)
                {
                    // Insert the new track at the appropriate position
                    playlistsEditorViewModel.AddTrack(trackVm.Track, targetTrackVm);
                }
                else
                {
                    // Add the track to the end if no target is found
                    playlistsEditorViewModel.AddTrack(trackVm.Track);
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