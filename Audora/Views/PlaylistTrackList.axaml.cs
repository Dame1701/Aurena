// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace Audora.Views;

public partial class PlaylistTrackList : UserControl
{
    public PlaylistTrackList()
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
        if (sender is ListBox targetListBox && e.Data.Get(nameof(TrackViewModel)) is TrackViewModel track)
        {
            var playlistEditorViewModel = targetListBox.DataContext as PlaylistEditorViewModel;
            playlistEditorViewModel?.AddTrackToPlaylist(track.Track);
        }
    }
}