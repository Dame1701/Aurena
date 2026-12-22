// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Services;

// A module that owns a persisted search index and can rebuild it from scratch on demand. The host's
// Indexing settings panel resolves every registered rebuilder and awaits them all, so each plugin's
// index (album, retro, …) is wiped and re-populated against the current database and current indexing
// code — the manual "force reindex" you'd otherwise do by deleting the index and restarting.
//
// Implemented by the plugin's existing media-library singleton; registered alongside it in DI. Public
// because the host (a different assembly) is the named consumer.
public interface ISearchIndexRebuilder
{
    // Human-readable label for the index this rebuilder owns, shown next to its progress in the UI.
    string Label { get; }

    // Clears the persisted index and re-indexes everything currently in the database. Already-indexed
    // entries are re-indexed too (that's the point) — the resumable id-diff is bypassed by the wipe.
    Task RebuildAsync(CancellationToken cancellationToken);
}