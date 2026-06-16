// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Aurena.Playlists.Events;

// Announces that a writer outside the desktop edit flow (the embedded Subsonic server, and in time the
// web API) committed a change to a playlist directly. Carries only the id: PlaylistMediaLibrary owns
// track resolution, so it reloads and re-resolves the row itself rather than trusting a partially
// resolved object from the external writer. This is a pure notification — nothing persists on it.
internal sealed record PlaylistChangedExternallyEvent(PlaylistId Id) : AppEvent, IDomainEvent;