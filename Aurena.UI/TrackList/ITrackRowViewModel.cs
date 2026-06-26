// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.UI.TrackList;

// A track row in a details track list (album, retro collection, playlist). Lets the shared
// PlayingRowPresenter find the playing row by identity and drive its breathing glow, without knowing
// each list's concrete row type or how it interleaves header rows. Header rows simply don't implement
// this, so the presenter skips them while still reporting indices that account for their positions.
public interface ITrackRowViewModel
{
    TrackId TrackId { get; }

    bool IsBreathing { get; set; }
}
