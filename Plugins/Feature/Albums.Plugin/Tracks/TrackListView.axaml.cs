// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables.Fluent;
using Aurena.UI.Input;
using Aurena.UI.Reactive;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Tracks;

internal partial class TrackListView : ReactiveUserControl<TrackListViewModel>, IReorderableList
{
    private readonly ListReorderPreview _preview;

    // What the preview is currently showing, and therefore exactly what the release commits — the rows
    // have visually moved by then, so re-reading the pointer position at the end would not agree with what
    // the user is looking at.
    private (TrackViewModel Target, bool InsertBefore)? _pending;

    public TrackListView()
    {
        InitializeComponent();
        TrackListBox.ContainerPrepared += OnContainerPrepared;
        // Disc headers are not positions of their own — dropping on one means the start of that disc.
        _preview = new ListReorderPreview(TrackListBox, item => item is TrackViewModel);

        // Bring the playing (or searched) row into view as the shared presenter requests it.
        this.WhenActivated(d => ViewModel?.ScrollToItemIndex
            .Subscribe(index => Dispatcher.UIThread.Post(
                () => TrackListBox.ScrollIntoView(index), DispatcherPriority.Background))
            .DisposeWith(d));
    }

    // Shows a row as picked up, on the press that starts a reorder. Refused while the edit session is
    // locked (a fingerprint scan is about to rewrite these very indices), which is the same rule the
    // reorder commands bind to — so the row never lifts for a gesture that would be ignored.
    public bool LiftRow(object row)
    {
        if (ViewModel is not { CanReorderTracks: true })
        {
            return false;
        }

        _preview.Lift(row);
        return true;
    }

    // Follows the pointer for the row in hand: the preview opens the space where it would land, and hands
    // back that position for the release to commit.
    public void UpdateReorder(PointerEventArgs e)
    {
        if (_preview.Update(e.GetPosition(TrackListBox)) is { Item: TrackViewModel target } resolved)
        {
            _pending = (target, resolved.InsertBefore);
        }
    }

    // Applies the move the preview has been showing, then puts the rows back to plain — the list is about
    // to be rebuilt in exactly the arrangement they are already drawn in, so nothing visibly changes.
    public void CommitReorder(object row)
    {
        var move = _pending;
        CancelReorder();

        if (move is { } target && row is TrackViewModel dragged && ViewModel is { } viewModel)
        {
            viewModel.MoveTrackTo(dragged, target.Target, target.InsertBefore);
        }
    }

    // Abandons the gesture with nothing moved — the pointer capture was taken away, or the press turned
    // out to be an ordinary click.
    public void CancelReorder()
    {
        _preview.End();
        _pending = null;
    }

    private static void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container is ListBoxItem item)
        {
            item.Classes.Set("group-header", item.DataContext is DiscGroupHeaderViewModel);
        }
    }
}