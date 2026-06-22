// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Playlists.Data.Models;

namespace Aurena.Playlists.Events;

internal sealed record AddPlaylistEvent(Playlist Playlist) : AppEvent, IDomainEvent, IAppCommand;