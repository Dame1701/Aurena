// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tracks;

// What one open editor hands each command it runs: the track list it edits, the edit session over it and the
// concurrency gate its writes share. The commands themselves hold no editor state, so they are plain
// singletons and take this per call instead of being built per editor.
internal sealed record EditorContext(IAlbumEditorHost Host, TrackEditSession Session, AlbumSaveConflictGate Conflict);
