// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record AlbumArtworkRequestEvent(Album Album) : AppEvent;