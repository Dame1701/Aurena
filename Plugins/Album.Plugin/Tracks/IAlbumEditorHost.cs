// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Audora.Core.Models;

namespace Album.Plugin.Tracks;

// The seam the metadata editor uses to reach back into the track list it edits. The editor owns the
// edit workflow and EditSession; the list (Tracks/Items/reorder/header) stays on TrackListViewModel,
// which implements this. Keeps the editor->list direction explicit so the two aren't circularly
// coupled by field.
internal interface IAlbumEditorHost
{
    ObservableCollection<TrackViewModel> Tracks { get; }

    TrackCollection? SelectedTrackCollection { get; }

    void RebuildItems();

    void SyncCollectionHeader();

    // Sorts the tracks by disc/index and rebuilds the item list (edit-mode "re-sort" applied on save).
    void ResortTracks();

    // Recomputes per-track move-up/down enablement after the track set or order changes.
    void UpdateMoveability();
}
