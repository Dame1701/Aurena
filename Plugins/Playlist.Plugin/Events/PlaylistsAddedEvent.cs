// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using MessagePack;

namespace Playlist.Plugin.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record PlaylistsAddedEvent(List<Playlist.Plugin.Models.Playlist> Playlists) : AppEvent;