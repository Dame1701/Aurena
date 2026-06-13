// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Playlists.Models;
using MessagePack;

namespace Aurena.Playlists.Events;

// Command: a view asks PlaylistMediaLibrary to persist this playlist. PlaylistMediaLibrary is the sole
// handler; after it commits it emits PlaylistUpdatedEvent (or PlaylistAddedEvent) as the notification
// that views refresh from. Keeping the save request and the change notification as separate events is
// what stops a refresh from looping back into another persist.
[MessagePackObject(true)]
public sealed record SavePlaylistEvent(Playlist Playlist) : AppEvent;
