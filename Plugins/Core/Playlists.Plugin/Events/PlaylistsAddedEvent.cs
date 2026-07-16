// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Aurena.Core.Events;
using Playlists.Plugin.Data.Models;

namespace Playlists.Plugin.Events;

internal sealed record PlaylistsAddedEvent(ImmutableArray<PlaylistSnapshot> Playlists) : AppEvent, IDomainEvent;