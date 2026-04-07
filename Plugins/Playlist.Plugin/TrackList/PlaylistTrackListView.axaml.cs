// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.ReactiveUI;

namespace Playlist.Plugin.TrackList;

public partial class PlaylistTrackListView : ReactiveUserControl<PlaylistTrackListViewModel>
{
    public PlaylistTrackListView()
    {
        InitializeComponent();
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
#pragma warning disable CS0618
        if (e.Data.Contains(nameof(PlaylistTrackItemViewModel)))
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

        if (source != target)
        {
            return;
        }

        if (e.Data.Get(nameof(PlaylistTrackItemViewModel)) is not PlaylistTrackItemViewModel oldItem)
        {
            return;
        }
#pragma warning restore CS0618

        if (target.DataContext is not PlaylistTrackListViewModel vm)
        {
            return;
        }

        var position = e.GetPosition(target);
        var newItem = GetItemAtPosition(target, position) as PlaylistTrackItemViewModel;

        vm.MoveTrack(oldItem, newItem);
    }

    private static object? GetItemAtPosition(ListBox listBox, Point position)
    {
        var element = listBox.InputHitTest(position) as Control;
        return element?.DataContext;
    }
}
