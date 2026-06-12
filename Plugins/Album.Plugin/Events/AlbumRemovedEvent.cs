// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;

namespace Album.Plugin.Events;

internal sealed record AlbumRemovedEvent(AlbumId Id) : AppEvent;