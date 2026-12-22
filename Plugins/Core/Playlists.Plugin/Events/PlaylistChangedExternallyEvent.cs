// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Events;

// Announces that a writer outside the desktop edit flow (the embedded Subsonic server, and in time the
// web API) committed a change to a playlist directly. Carries only the id: PlaylistMediaLibrary owns
// track resolution, so it reloads and re-resolves the row itself rather than trusting a partially
// resolved object from the external writer. This is a pure notification — nothing persists on it.
internal sealed record PlaylistChangedExternallyEvent(PlaylistId Id) : AppEvent, IDomainEvent;