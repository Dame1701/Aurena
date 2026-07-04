// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Core.TypedIds;
using ModelContextProtocol.Server;

namespace Assistant.Plugin;

// Search + play: the two tools that turn "play a classical track" into a real action. They reuse the
// existing command surface — search fans out over every plugin's IRemoteSearchProvider (the same seam
// Remote Web uses), play resolves the collection through the shared ITrackStore hydration path and
// announces the change on the bus via PublishTrackChange. Errors are returned as model-readable strings
// (not thrown): a bad ref is a recovery prompt the agent loop can act on, not a hard failure.
[McpServerToolType]
internal sealed class LibraryTools
{
    // Cap the result list so a broad query can't flood the model's context (short tool results keep the
    // agent loop cheap and focused). The model can refine the query if it needs something not shown.
    private const int MaxResults = 20;

    // Splits a track ref into its collection and track halves. Album/collection refs have no track half.
    private const char RefSeparator = ':';

    [McpServerTool(Name = "search_library")]
    [Description("Searches the music library by free text — track title, artist, album or genre. Returns "
                + "matching tracks and albums, each with a 'ref' token to pass to the play tool.")]
    public static async Task<string> SearchLibrary(
        string query,
        IEnumerable<IRemoteSearchProvider> providers,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "ERROR: provide a search term — an artist, album, track title or genre.";
        }

        // Query every provider (Albums, Retro, Podcasts, Playlists…) and merge — the same aggregation
        // Remote Web does, so search already spans all sources. But interleave the per-provider lists
        // round-robin before capping: the retro index returns thousands of hits and a flat SelectMany +
        // cap would let it crowd albums/tracks out of the top results entirely. Round-robin gives each
        // source fair representation within the cap. (True global relevance ranking is a later job.)
        var perProvider = await Task.WhenAll(
            providers.Select(async p => (await p.SearchAsync(query, ct)).ToList()));

        var results = InterleaveRoundRobin(perProvider)
            .Take(MaxResults)
            .ToList();

        if (results.Count == 0)
        {
            return $"No results for \"{query}\".";
        }

        var lines = results.Select(r =>
        {
            // A track result carries its owning CollectionId; an album/collection result is its own id.
            var reference = r.CollectionId is null ? r.Id : $"{r.CollectionId}{RefSeparator}{r.Id}";
            var artist = r.Artist is null ? "" : $" by {r.Artist}";
            var from = r.Subtitle is null ? "" : $" (from {r.Subtitle})";
            return $"{r.Type}: \"{r.Title}\"{artist}{from} — ref={reference}";
        });

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = "play")]
    [Description("Plays a track or album returned by search_library. Pass the exact 'ref' token from one "
                + "of that tool's results.")]
    public static async Task<string> Play(
        [Description("A 'ref' token from a search_library result.")] string reference,
        IEnumerable<ITrackStore> trackStores,
        IMemoryMessageBus bus)
    {
        var parts = reference.Split(RefSeparator);
        if (!Guid.TryParse(parts[0], out var collectionGuid))
        {
            return $"ERROR: \"{reference}\" is not a valid ref. Use a ref token from a search_library result.";
        }

        var collection = await ResolveCollectionAsync(collectionGuid, trackStores);
        if (collection is null)
        {
            return $"ERROR: nothing found for ref \"{reference}\". Run search_library again to get a fresh ref.";
        }

        var trackIndex = 0;
        if (parts.Length > 1)
        {
            TrackId trackId;
            try
            {
                trackId = TrackId.Parse(parts[1]);
            }
            catch
            {
                return $"ERROR: \"{parts[1]}\" is not a valid track id.";
            }

            trackIndex = collection.OrderedTracks.FindIndex(t => t.Id == trackId);
            if (trackIndex < 0)
            {
                return $"ERROR: that track is no longer in \"{collection.Name}\". Search again for a fresh ref.";
            }
        }

        // Navigate the UI to the collection (so the user sees what the assistant started), then announce
        // the track change — the same two-step Remote Web uses. PublishTrackChange freezes the live
        // collection into an immutable snapshot before it goes on the bus.
        bus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        bus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, collection));
        bus.PublishTrackChange(collection, trackIndex);

        var track = collection.OrderedTracks.ElementAtOrDefault(trackIndex);
        return $"Playing \"{track?.Name}\" from \"{collection.Name}\".";
    }

    // Takes one result from each provider's list in turn (all first hits, then all seconds, …) so a
    // broad query surfaces a mix of sources rather than exhausting one before the next. Each provider's
    // own internal ordering is preserved within its slots.
    private static IEnumerable<RemoteSearchResult> InterleaveRoundRobin(IReadOnlyList<List<RemoteSearchResult>> lists)
    {
        for (var slot = 0; ; slot++)
        {
            var anyAtThisSlot = false;
            foreach (var list in lists)
            {
                if (slot < list.Count)
                {
                    anyAtThisSlot = true;
                    yield return list[slot];
                }
            }

            if (!anyAtThisSlot)
            {
                yield break;
            }
        }
    }

    private static async Task<TrackCollection?> ResolveCollectionAsync(
        Guid id, IEnumerable<ITrackStore> trackStores)
    {
        foreach (var store in trackStores)
        {
            var collection = await store.GetHydratedItemAsync(id);
            if (collection is not null)
            {
                return collection;
            }
        }

        return null;
    }
}
