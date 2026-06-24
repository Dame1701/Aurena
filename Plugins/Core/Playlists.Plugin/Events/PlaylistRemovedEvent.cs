// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Events;

internal sealed record PlaylistRemovedEvent(PlaylistId Id) : AppEvent, IDomainEvent;