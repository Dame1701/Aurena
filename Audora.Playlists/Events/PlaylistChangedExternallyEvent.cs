// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Playlists.Events;

// Announces that a writer outside the desktop edit flow (the embedded Subsonic server, and in time the
// web API) committed a change to a playlist directly. Carries only the id: PlaylistMediaLibrary owns
// track resolution, so it reloads and re-resolves the row itself rather than trusting a partially
// resolved object from the external writer. This is a pure notification — nothing persists on it.
[MessagePackObject(true)]
public sealed record PlaylistChangedExternallyEvent(PlaylistId Id) : AppEvent;
