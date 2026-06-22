// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Playlists.Data.Models;

namespace Aurena.Playlists.Services;

// Re-runs a smart playlist's query and re-resolves its tracks in place, so opening or selecting it shows
// the current results rather than the snapshot from the last library load. A no-op for manual playlists
// (their tracks are stored, not computed). Implemented by PlaylistMediaLibrary, which owns the engine and
// the resolve pipeline; exposed as a seam so the view models can refresh-before-open without depending on
// the hosted service directly. Public because the public view models (XAML/DI-constructed) take it as a
// constructor dependency.
public interface ISmartPlaylistRefresher
{
    Task RefreshAsync(Playlist playlist);
}