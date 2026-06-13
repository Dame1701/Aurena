// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using ReactiveUI;

namespace Aurena.Playlists.TrackList;

public class PlaylistTrackItemViewModel(ITrack track) : ReactiveObject
{
    public ITrack Track { get; } = track;
}