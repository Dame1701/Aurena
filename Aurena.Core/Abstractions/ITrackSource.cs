// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
}