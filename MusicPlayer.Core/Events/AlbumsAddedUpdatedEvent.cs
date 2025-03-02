// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record AlbumsAddedUpdatedEvent(List<Album> Albums, bool Added) : AppEvent;