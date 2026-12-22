// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Input;
using Avalonia.Controls;
using Avalonia.Input;

namespace Aurena.UI.Common;

// The "Up Next" list and its reordering. The panel never mutates the queue: a finished gesture publishes
// the move as a command, the audio lane applies it, and the resulting PlayQueueChangedEvent rebuilds these
// rows — so what is on screen afterwards is the queue the player is actually going to play, not a local
// guess. The gesture itself is plain pointer capture; a row never leaves this list, so there is nothing for
// the platform's drag machinery to carry.
public partial class PlayQueueView : UserControl, IReorderableList
{
    private readonly ListReorderPreview _preview;

    // What the preview is currently showing, and therefore exactly what the release commits — the rows
    // have visually moved by then, so re-reading the pointer position at the end would not agree with what
    // the user is looking at.
    private (PlayQueueItemViewModel Target, bool InsertBefore)? _pending;

    public PlayQueueView()
    {
        InitializeComponent();
        _preview = new ListReorderPreview(QueueListBox);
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
        if (_preview.Update(e.GetPosition(QueueListBox)) is { Item: PlayQueueItemViewModel target } resolved)
        {
            _pending = (target, resolved.InsertBefore);
        }
    }

    /// <summary>
    ///     Asks for the move the preview has been showing, then puts the rows back to plain. The queue
    ///     answers with a rebuilt list in that same arrangement, so nothing visibly changes.
    /// </summary>
    public void CommitReorder(object row)
    {
        var move = _pending;
        CancelReorder();

        if (move is { } target && row is PlayQueueItemViewModel dragged
                               && DataContext is PlayQueueViewModel viewModel)
        {
            viewModel.RequestMove(dragged.EntryId, target.Target.EntryId, target.InsertBefore);
        }
    }

    /// <summary>
    ///     Abandons the gesture with nothing moved — the pointer capture was taken away, or the press
    ///     turned out to be an ordinary click.
    /// </summary>
    public void CancelReorder()
    {
        _preview.End();
        _pending = null;
    }
}