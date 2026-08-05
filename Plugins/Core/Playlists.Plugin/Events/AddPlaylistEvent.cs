// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Events;

internal sealed record AddPlaylistEvent(PlaylistWrite Playlist) : AppEvent, IDomainEvent, IAppCommand;