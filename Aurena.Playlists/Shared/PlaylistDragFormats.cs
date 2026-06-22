// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Playlists.Editor;
using Aurena.Playlists.TrackList;
using Avalonia.Input;

namespace Aurena.Playlists.Shared;

internal static class PlaylistDragFormats
{
    internal static readonly DataFormat<TrackItemViewModel> TrackItem =
        DataFormat.CreateInProcessFormat<TrackItemViewModel>(nameof(TrackItemViewModel));

    internal static readonly DataFormat<PlaylistTrackItemViewModel> PlaylistTrackItem =
        DataFormat.CreateInProcessFormat<PlaylistTrackItemViewModel>(nameof(PlaylistTrackItemViewModel));
}