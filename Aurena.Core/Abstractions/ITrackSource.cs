// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Abstractions;

public interface ITrackSource
{
    SourceId SourceId { get; }
    Task<ITrack?> ResolveAsync(string trackId);

    // Resolve many ids in one call so callers building large track lists (playlists) avoid a per-track
    // database round trip. The default falls back to per-id resolution; a source backed by a database
    // should override with a single batched query. Unresolvable ids are omitted, so the result may be
    // shorter than the input and is not positionally aligned with it — callers match results back by Id.
    async Task<IReadOnlyList<ITrack>> ResolveManyAsync(IReadOnlyList<string> trackIds)
    {
        var resolved = new List<ITrack>(trackIds.Count);
        foreach (var trackId in trackIds)
        {
            if (await ResolveAsync(trackId) is { } track)
            {
                resolved.Add(track);
            }
        }

        return resolved;
    }

    // Of the given ids, which this source still holds — a cheap existence check for the orphaned-metadata
    // consistency sweep, which must test a whole library's worth of ids (loudness has one row per track)
    // without hydrating the live ones. The default resolves them (so any source works unmodified); a
    // database-backed source should override with a single id-only query.
    async Task<IReadOnlySet<string>> FilterExistingAsync(
        IReadOnlyList<string> trackIds, CancellationToken cancellationToken = default)
        => (await ResolveManyAsync(trackIds)).Select(t => t.Id.ToString()).ToHashSet();
}