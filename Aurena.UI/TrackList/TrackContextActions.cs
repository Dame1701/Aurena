// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;

namespace Aurena.UI.TrackList;

// Builds the context-menu entries for a track row from the contributed ITrackContextActions. One shared,
// host-registered helper every details track list injects, so the "which actions apply to this row" logic
// (discover contributors, filter by CanExecute, wrap as bindable entries) lives in one place rather than
// being re-implemented per plugin. A contributor's absence just yields fewer entries — never an error.
public sealed class TrackContextActions(IEnumerable<ITrackContextAction> actions)
{
    private readonly IReadOnlyList<ITrackContextAction> _actions = actions.ToList();

    // The entries to show for the clicked row: every contributed action that accepts this track in its
    // collection, ordered by each action's Order (ascending) so the menu reads by frequency regardless of the
    // assembly registration order. Empty when nothing applies (the view shows no menu). The caller passes the
    // row's authoritative index within the collection (it knows it; ITrack.Index can differ).
    public IReadOnlyList<TrackContextActionViewModel> Build(ITrack track, TrackCollection collection, int index)
    {
        var context = new TrackActionContext(track, collection, index);
        return
        [
            .. _actions
                .Where(action => action.CanExecute(context))
                .OrderBy(action => action.Order)
                .Select(action => new TrackContextActionViewModel(action, context))
        ];
    }
}