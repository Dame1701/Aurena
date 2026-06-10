// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;
using MessagePack;

namespace Album.Plugin.Events;

// Asks the library to hydrate a full album (with its tracks) from the database and browse to it.
// Album summaries are held in memory track-less, so the grid/search publish this instead of a
// fully-populated album; AlbumMediaLibrary loads the tracks on demand and raises the browse event.
[MessagePackObject(true)]
public sealed record OpenAlbumRequestEvent(AlbumId Id, TrackId? FocusTrackId = null) : AppEvent;
