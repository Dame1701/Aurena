// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Events;

internal sealed record AddPlaylistEvent(Playlist Playlist) : AppEvent, IDomainEvent, IAppCommand;