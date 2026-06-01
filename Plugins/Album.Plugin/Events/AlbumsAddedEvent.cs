// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


using Audora.Core.Events;
using MessagePack;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Events;

[MessagePackObject(true)]
public sealed record AlbumsAddedEvent(List<Models.Album> Albums, bool PreSorted = false, bool IsInitialBatch = false)
    : AppEvent;