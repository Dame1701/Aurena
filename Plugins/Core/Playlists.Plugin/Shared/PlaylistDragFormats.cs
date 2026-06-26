// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Input;
using Playlists.Plugin.Editor;
using Playlists.Plugin.TrackList;

namespace Playlists.Plugin.Shared;

internal static class PlaylistDragFormats
{
    internal static readonly DataFormat<TrackItemViewModel> TrackItem =
        DataFormat.CreateInProcessFormat<TrackItemViewModel>(nameof(TrackItemViewModel));

    internal static readonly DataFormat<PlaylistTrackItemViewModel> PlaylistTrackItem =
        DataFormat.CreateInProcessFormat<PlaylistTrackItemViewModel>(nameof(PlaylistTrackItemViewModel));
}