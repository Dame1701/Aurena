// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Events;

// Command: a view asks PlaylistMediaLibrary to persist this playlist. PlaylistMediaLibrary is the sole
// handler; after it commits it emits PlaylistUpdatedEvent (or PlaylistAddedEvent) as the notification
// that views refresh from. Keeping the save request and the change notification as separate events is
// what stops a refresh from looping back into another persist.
internal sealed record SavePlaylistEvent(PlaylistWrite Playlist) : AppEvent, IDomainEvent, IAppCommand;