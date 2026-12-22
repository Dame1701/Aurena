// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Albums.Plugin.Tracks;

// The seam the metadata editor uses to reach back into the track list it edits. The editor owns the
// edit workflow and EditSession; the list (Tracks/Items/reorder/header) stays on TrackListViewModel,
// which implements this. Keeps the editor->list direction explicit so the two aren't circularly
// coupled by field. The operations say what the editor wants shown; how the list rebuilds itself to
// show it, and in what order, is the list's business.
internal interface IAlbumEditorHost
{
    // The rows in the order shown. The list owns them; the editor reads them and, to abandon an edit, asks for
    // a row to be moved.
    IReadOnlyList<TrackViewModel> Tracks { get; }

    void MoveTrack(int fromIndex, int toIndex);

    TrackCollection? SelectedTrackCollection { get; }

    // Sorts the tracks by disc/index and shows the result (the edit-mode "re-sort" applied on save).
    void ApplyEditedOrder();

    // The model now holds the saved edits: show them in the rows and the header.
    void RefreshAfterSave();

    // Edit mode has ended: show the rows as plain view-mode rows again.
    void RefreshAfterEditEnds();
}
