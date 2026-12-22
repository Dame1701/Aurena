// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;

namespace Aurena.UI.TrackList;

// A track row in a details track list (album, retro collection, playlist). Lets the shared
// PlayingRowPresenter find the playing row by identity and drive its breathing glow, and lets
// TrackDetailsViewModelBase reflect a shared-library change onto the matching rows — neither knowing each
// list's concrete row type or how it interleaves header rows. Header rows simply don't implement this, so
// they are skipped while the presenter still reports indices that account for their positions.
public interface ITrackRowViewModel
{
    // The song this row stands for. Its (SourceId, Id) is the identity the shared rating, favourite and
    // loudness stores are keyed by, so it is what an incoming change is matched against.
    ITrack Track { get; }

    // The song's rating and favourite ("love") state, not the row's: hydrated from IRatingService /
    // IFavouriteService by the list VM, written back through them, and re-applied here whenever either
    // changes elsewhere (another view, a Subsonic client).
    int Rating { get; set; }

    bool IsFavourite { get; set; }

    bool IsBreathing { get; set; }
}
