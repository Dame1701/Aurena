// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.Search;

// Surfaces retro collections and their subsongs to the remote web search. Mirrors
// AlbumRemoteSearchProvider: the singleton search index resolves hits to ids, then a short-lived scope
// turns those ids back into displayable summaries/tracks. Emits two result types — "retrocollection"
// and "retrotrack" — which the web client filters and icons separately.
//
// Collection ids cross the remote boundary as bare guids (the remote handlers and ITrackStore both deal
// in Guid, via Guid.TryParse), so a RetroCollectionId must be unwrapped — its prefixed ToString() would
// fail Guid.TryParse and the play/browse call would 404. Track ids stay in their prefixed TrackId form:
// the play handler round-trips them through TrackId.Parse and matches RetroTrack.Id.
internal sealed class RetroRemoteSearchProvider(
    RetroSearchService searchService,
    IServiceScopeFactory scopeFactory) : IRemoteSearchProvider, IJukeboxTrackSource
{
    public string ProviderName => "Retro";

    public IReadOnlyCollection<string> JukeboxTrackTypes => ["retrotrack"];

    public async Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        var collectionIds = searchService.SearchCollections(query);
        var trackHits = searchService.SearchTracks(query);

        var results = new List<RemoteSearchResult>();

        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        // One summary fetch covers both the collection hits and the owning collections of the track
        // hits (needed for each track's artist/collection-name subtitle).
        var summaryIds = collectionIds.Concat(trackHits.Select(h => h.CollectionId)).Distinct().ToList();
        var summaries = await repo.GetCollectionSummariesByIdsAsync(summaryIds, ct);
        var summaryById = summaries.ToDictionary(s => s.Id);

        foreach (var collectionId in collectionIds)
        {
            if (!summaryById.TryGetValue(collectionId, out var summary))
            {
                continue;
            }

            results.Add(new RemoteSearchResult(
                ((Guid)summary.Id).ToString(),
                "retrocollection",
                RetroCollectionNaming.DisplayName(summary.CustomName, summary.Name),
                summary.CustomArtist,
                null));
        }

        if (trackHits.Count == 0)
        {
            return results;
        }

        var tracks = await repo.GetTracksByIdsAsync(trackHits.Select(h => h.TrackId).ToList(), ct);
        var trackById = tracks.ToDictionary(t => t.Id);

        foreach (var (trackId, collectionId) in trackHits)
        {
            if (!trackById.TryGetValue(trackId, out var track))
            {
                continue;
            }

            summaryById.TryGetValue(collectionId, out var summary);

            results.Add(new RemoteSearchResult(
                track.Id.ToString(),
                "retrotrack",
                track.CustomName is { Length: > 0 } ? track.CustomName : track.DisplayFileName,
                summary?.CustomArtist,
                summary is null ? null : RetroCollectionNaming.DisplayName(summary.CustomName, summary.Name),
                ((Guid)collectionId).ToString()));
        }

        return results;
    }
}