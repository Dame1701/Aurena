// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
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

    // The glyph shown beside the label, matching the icon'd collection context menus. Optional: null renders
    // a label-only entry (the menu keeps its icon column, so text still aligns with the icon'd entries).
    IconDescriptor? IconKind { get; }

    // Where this entry sits in the row menu, ascending (lower = higher up). Actions are contributed from
    // several assemblies whose registration order isn't guaranteed, so this — not registration order — is what
    // makes the menu deterministic and lets it read by frequency: playback at the top, the reveal utility last.
    // Convention: primary playback ~10-20, navigation ~30, tools ~40, the "Locate file" utility ~100 (last).
    int Order { get; }

    bool CanExecute(TrackActionContext context);
    void Execute(TrackActionContext context);
}