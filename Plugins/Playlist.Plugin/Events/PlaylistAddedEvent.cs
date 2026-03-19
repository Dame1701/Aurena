// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Playlist.Plugin.Events;

[MessagePackObject(true)]
public sealed record PlaylistAddedEvent(Models.Playlist Playlist) : AppEvent;