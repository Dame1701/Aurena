// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Playlists.Models;
using MessagePack;

namespace Aurena.Playlists.Events;

[MessagePackObject(true)]
public sealed record PlaylistsAddedEvent(List<Playlist> Playlists) : AppEvent;