// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Events;

internal sealed record PlaylistUpdatedEvent(PlaylistSnapshot Playlist) : AppEvent, IDomainEvent;