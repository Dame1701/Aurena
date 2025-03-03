// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace MusicPlayer.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public record AlbumViewChangedEvent(AlbumTrackListView NewTrackListView) : AppEvent;