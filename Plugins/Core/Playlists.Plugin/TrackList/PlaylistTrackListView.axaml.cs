// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

public partial class PlaylistTrackListView : ReactiveUserControl<PlaylistTrackListViewModel>, IReorderableList
{
    private readonly ListReorderPreview _preview;

    // What the preview is currently showing, and therefore exactly what a drop commits — the rows have
    // visually moved by drop time, so re-reading the pointer position then would not agree with what the
    // user is looking at.
    private (PlaylistTrackItemViewModel Target, bool InsertBefore)? _pending;

    public PlaylistTrackListView()
    {
        InitializeComponent();
        _preview = new ListReorderPreview(TrackListBox);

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

    /// <summary>Shows a row as picked up, on the press that starts a reorder.</summary>
    public bool LiftRow(object row)
    {
        _preview.Lift(row);
        return true;
    }

    /// <summary>
    ///     Follows the pointer for the row in hand: the preview opens the space where it would land, and
    ///     hands back that position for the release to commit.
    /// </summary>
    public void UpdateReorder(PointerEventArgs e)
    {
        if (_preview.Update(e.GetPosition(TrackListBox)) is { Item: PlaylistTrackItemViewModel target } resolved)
        {
            _pending = (target, resolved.InsertBefore);
        }
    }

    /// <summary>Applies the move the preview has been showing, then puts the rows back to plain.</summary>
    public void CommitReorder(object row)
    {
        var move = _pending;
        CancelReorder();

        if (move is { } target && row is PlaylistTrackItemViewModel dragged && ViewModel is { } viewModel)
        {
            viewModel.MoveTrack(dragged, target.Target, target.InsertBefore);
        }
    }

    /// <summary>Puts the rows back with nothing moved.</summary>
    public void CancelReorder()
    {
        _preview.End();
        _pending = null;
    }

    // Only tracks arriving from another list reach these: reordering never leaves this list, so it is a
    // pointer gesture rather than a drag session.
    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not null
            ? DragDropEffects.Move
            : DragDropEffects.None;
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (sender is ListBox { DataContext: PlaylistTrackListViewModel vm }
            && e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is ITrack droppedTrack)
        {
            vm.AddTrack(droppedTrack);
        }
    }
}
