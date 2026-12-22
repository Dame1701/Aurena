// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Albums;

// Asks the workflow engine to deep-measure one album's loudness, and owns how an album is named in that
// request: the engine's scoped-analysis events carry an opaque key, which only this plugin reads back as an
// album id.
internal sealed class AlbumLoudnessRequests(IWorkflowEngine workflowEngine)
{
    internal static string ScopeKeyFor(AlbumId id) => id.ToString();

    internal static bool TryAlbumIdFrom(string scopeKey, out AlbumId id) => AlbumId.TryParse(scopeKey, out id);

    // The same engine node the Scan tab's per-pool sweep runs, scoped to this album and forced: an explicit
    // request means "measure it now", where a sweep skips what it has already done. Only the album id crosses
    // into the workflow; the node re-derives the tracks when it runs, so a replay after a restart still
    // measures what the album holds then.
    //
    // Deliberately NOT on the media-library scan lane: the point of the action is a quick answer for one album
    // while the long library scan grinds on behind it, and claiming that lane would queue it behind the very
    // scan the user is stepping around. It takes a scan slot and runs alongside instead -- the two analyses
    // measure different tracks, and the loudness store serialises its own writes, so overlapping costs only
    // CPU. The key it does take is this album's own, so a double-click can't measure it twice at once.
    //
    // Nothing here refreshes the UI: each measurement publishes TrackLoudnessChangedEvent and the open track
    // list updates the row in place.
    internal async Task RequestAsync(Models.AlbumSnapshot album)
        => await workflowEngine.SubmitAsync(new WorkflowDefinition(
            $"Analyse loudness — {album.Name}",
            [
                new WorkflowNodeDefinition(
                    ScopedLoudnessAnalysisNodeParameters.NodeName,
                    new ScopedLoudnessAnalysisNodeParameters(
                        AlbumFacetMapper.Source, ScopeKeyFor(album.Id), true))
            ],
            new WorkflowResourceKey($"analyse-loudness:{album.Id}")));
}
