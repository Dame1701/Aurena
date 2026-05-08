// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Playlists.Models;
using MessagePack;

namespace Audora.Playlists.Events;

[MessagePackObject(true)]
public sealed record PlaylistsAddedEvent(List<Playlist> Playlists) : AppEvent;