// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.UI.TrackList;

namespace Aurena.UI;

/// <summary>
///     A contributed action on a track-list row's context menu — "Extract Tracks", "Play Next", "Add to
///     Queue". Contributed and discovered: a details track list renders whichever actions <see cref="CanExecute" />
///     accepts for the clicked row, so a contributor's absence simply removes its entry, never breaks the menu.
///     The action receives the full <see cref="TrackActionContext" /> (track + its collection), so host-level
///     actions like the play queue can act on the track's position within its collection.
/// </summary>
public interface ITrackContextAction
{
    string Label { get; }
    bool CanExecute(TrackActionContext context);
    void Execute(TrackActionContext context);
}
