// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.UI.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Playlists.Plugin.Data.Models;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Editor;

public partial class PlaylistTracksView : ReactiveUserControl<PlaylistsEditorViewModel>, IReorderableList
{
    private readonly ListReorderPreview _preview;

    // What the preview is currently showing, and therefore exactly what a drop commits — the rows have
    // visually moved by drop time, so re-reading the pointer position then would not agree with what the
    // user is looking at.
    private (TrackItemViewModel Target, bool InsertBefore)? _pending;

    public PlaylistTracksView()
    {
        InitializeComponent();
        _preview = new ListReorderPreview(TrackListBox);
    }

    /// <summary>Shows a row as picked up, on the press that starts a reorder.</summary>
    public bool LiftRow(object row)
    {
        // A smart playlist's order comes from its query, and with no playlist selected there is nothing to
        // reorder — in both cases the press stays an ordinary click.
        if (ViewModel is not { IsSelectedPlaylistEditable: true })
        {
            return false;
        }

        _preview.Lift(row);
        return true;
    }

    /// <summary>
    ///     Follows the pointer for the row in hand: the preview opens the space where it would land, and
    ///     hands back that position for the release to commit.
    /// </summary>
    public void UpdateReorder(PointerEventArgs e)
    {
        if (_preview.Update(e.GetPosition(TrackListBox)) is { Item: TrackItemViewModel target } resolved)
        {
            _pending = (target, resolved.InsertBefore);
        }
    }

    /// <summary>Applies the move the preview has been showing, then puts the rows back to plain.</summary>
    public void CommitReorder(object row)
    {
        var move = _pending;
        CancelReorder();

        if (move is { } target && row is TrackItemViewModel dragged && ViewModel is { } viewModel)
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

    // A track arriving from another list (an album, search results) has no row here to slide, so it is
    // placed by where the pointer is rather than previewed.
    private static (TrackItemView? view, bool insertBefore) FindInsertionTarget(ListBox listBox, DragEventArgs e)
    {
        var listBoxPos = e.GetPosition(listBox);
        var current = listBox.InputHitTest(listBoxPos) as Control;

        while (current is not null and not TrackItemView)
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
        return (itemView, relY < itemView.Bounds.Height / 2);
    }

    // Only tracks arriving from another list (an album, search results) reach these: reordering never
    // leaves this list, so it is a pointer gesture rather than a drag session. An incoming track has no row
    // here to slide, so it is placed by where the pointer is rather than previewed.
    // ReSharper disable once UnusedMember.Local
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        // A track can only be dropped when an editable playlist is selected to receive it. With none
        // selected AddTrack would silently discard the drop, and a smart playlist's contents come from
        // its query — so in both cases show the "not allowed" cursor instead.
        e.DragEffects = e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not null
                        && sender is ListBox { DataContext: PlaylistsEditorViewModel { IsSelectedPlaylistEditable: true } }
            ? DragDropEffects.Move
            : DragDropEffects.None;
    }

    // ReSharper disable once UnusedMember.Local
    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (sender is not ListBox target
            || target.DataContext is not PlaylistsEditorViewModel viewModel
            || !viewModel.IsSelectedPlaylistEditable
            || e.DataTransfer.TryGetValue(DragFormats.AlbumTrack) is not ITrack track)
        {
            return;
        }

        var (itemView, insertBefore) = FindInsertionTarget(target, e);
        var playlistTrack = PlaylistTrack.Describing(track);

        if (itemView?.DataContext is TrackItemViewModel targetTrackItemVm)
        {
            var baseIndex = viewModel.PlaylistTracks.IndexOf(targetTrackItemVm);
            var insertIndex = insertBefore ? baseIndex : baseIndex + 1;
            viewModel.AddTrack(playlistTrack, insertIndex);
        }
        else
        {
            viewModel.AddTrack(playlistTrack);
        }
    }
}
