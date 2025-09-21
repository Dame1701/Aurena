// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Album.Plugin.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record MediaBrowserAlbumUpdatedEvent(Models.Album Album) : AppEvent;