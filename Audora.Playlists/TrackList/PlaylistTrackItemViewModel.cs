// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Abstractions;
using ReactiveUI;

namespace Audora.Playlists.TrackList;

public class PlaylistTrackItemViewModel(ITrack track) : ReactiveObject
{
    public ITrack Track { get; } = track;
}