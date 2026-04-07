// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using ReactiveUI;

namespace Playlist.Plugin.TrackList;

public class PlaylistTrackItemViewModel(Track track) : ReactiveObject
{
    public Track Track { get; } = track;
}
