// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Playlists.Plugin.Services;

// Re-runs a smart playlist's query so opening or selecting it shows the current results rather than the
// rows from the last library load, returning a fresh immutable snapshot. A no-op for manual playlists
// (their rows are stored, not computed) — the passed snapshot is returned unchanged. Implemented by
// PlaylistMediaLibrary, which owns the engine and the resolve pipeline; exposed as a seam so the view
// models can refresh-before-open without depending on the hosted service directly. Typed against the
// public TrackCollectionSnapshot base (the internal PlaylistSnapshot flows through it) so this stays a
// public seam the XAML/DI view models can take without leaking the internal type.
public interface ISmartPlaylistRefresher
{
    Task<TrackCollectionSnapshot> RefreshAsync(TrackCollectionSnapshot playlist);
}