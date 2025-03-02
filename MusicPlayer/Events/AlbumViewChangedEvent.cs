// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Events;
using MusicPlayer.Models;

namespace MusicPlayer.Events;

public record AlbumViewChangedEvent(AlbumTrackListView NewTrackListView) : AppEvent;