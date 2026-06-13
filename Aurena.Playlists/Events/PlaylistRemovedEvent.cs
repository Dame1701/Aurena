// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;
using MessagePack;

namespace Aurena.Playlists.Events;

[MessagePackObject(true)]
public sealed record PlaylistRemovedEvent(PlaylistId Id) : AppEvent;