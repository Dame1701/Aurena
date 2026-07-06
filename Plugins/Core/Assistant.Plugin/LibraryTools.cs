// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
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
                 + "matching tracks and albums, each with a 'ref' token to pass to the play tool. Pass "
                 + "'platform' to restrict to a computer/machine (e.g. \"Amstrad\", \"C64\").")]
    public static async Task<string> SearchLibrary(
        string query,
        [Description("Optional target computer/machine to restrict retro results, e.g. \"Amstrad\", \"C64\", "
                     + "\"Spectrum\". Omit for a normal search.")]
        string? platform,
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

        // A requested machine keeps only results on that platform (which drops every non-retro hit, since
        // those carry no platform) — exactly what "search for X on the C64" asks for.
        if (!string.IsNullOrWhiteSpace(platform) && ComputerPlatformAliases.TryResolve(platform, out var wanted))
        {
            perProvider = perProvider
                .Select(list => list.Where(r => r.Platform == wanted).ToList())
                .ToArray();
        }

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
            // Show the machine for retro hits so the user/model can tell versions apart.
            var machine = r.Platform is { } p and not ComputerPlatform.Unknown
                ? $" [{ComputerPlatformAliases.DisplayName(p)}]"
                : "";
            return $"{r.Type}: \"{r.Title}\"{artist}{from}{machine} — ref={reference}";
        });

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = "play")]
    [Description("Plays a track. Pass the NAME of a song or album (e.g. \"Sweet Child O' Mine\") and the best "
                 + "match is found and played automatically — no need to search first. Alternatively pass an "
                 + "exact 'ref' token from a search_library result. Prefer passing the name directly. If the "
                 + "user names a computer or machine (\"HydroFool on the Amstrad\", \"the C64 version\"), pass "
                 + "that as 'platform' so the right version of a retro tune is chosen.")]
    public static async Task<string> Play(
        [Description("A song or album name to play, or a 'ref' token from a search_library result.")]
        string reference,
        [Description("Optional target computer/machine for retro tunes that exist on several systems, e.g. "
                     + "\"Amstrad\", \"C64\", \"Spectrum\". Omit for ordinary music.")]
        string? platform,
        IEnumerable<IRemoteSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        IMemoryMessageBus bus,
        CancellationToken ct)
    {
        // A search_library ref is "<collectionId>" (album) or "<collectionId>:<trackId>" (track). Anything
        // that isn't a ref is treated as free text: we search and resolve the best match ourselves, so a
        // small model never has to pick from a list or echo a ~77-char compound ref (both unreliable).
        // Stays stateless — we re-resolve rather than caching the last search.
        Guid collectionGuid;
        TrackId? trackId = null;

        var parts = reference.Split(RefSeparator);
        if (Guid.TryParse(parts[0], out collectionGuid))
        {
            if (parts.Length > 1)
            {
                try
                {
                    trackId = TrackId.Parse(parts[1]);
                }
                catch
                {
                    return $"ERROR: \"{parts[1]}\" is not a valid track id.";
                }
            }
        }
        else
        {
            var match = await ResolveBestMatchAsync(reference, platform, providers, ct);
            if (match is null)
            {
                return string.IsNullOrWhiteSpace(platform)
                    ? $"No music found for \"{reference}\"."
                    : $"No {platform.Trim()} version of \"{reference}\" found.";
            }

            (collectionGuid, trackId) = match.Value;
        }

        var collection = await ResolveCollectionAsync(collectionGuid, trackStores);
        if (collection is null)
        {
            return $"ERROR: nothing found for \"{reference}\". Try a different name, or search_library first.";
        }

        var trackIndex = 0;
        if (trackId is not null)
        {
            trackIndex = collection.OrderedTracks.FindIndex(t => t.Id == trackId.Value);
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

    // Resolves a free-text play request to a specific (collection, track?) pair. Prefers the track whose
    // title matches the request — an exact match (ignoring case and punctuation) first, else the top-ranked
    // track result — so "play sweet child o mine" lands on that song rather than a same-word neighbour
    // ("Destiny's Child") or an album's first track. Falls back to the best non-track result (an album),
    // played from its first track. Returns null when nothing matched. Doing the pick here rather than in
    // the model keeps ref-selection out of the probabilistic core, where it proved unreliable.
    private static async Task<(Guid Collection, TrackId? Track)?> ResolveBestMatchAsync(
        string query, string? platform, IEnumerable<IRemoteSearchProvider> providers, CancellationToken ct)
    {
        var perProvider = await Task.WhenAll(
            providers.Select(async p => (await p.SearchAsync(query, ct)).ToList()));

        // Each provider's list is already relevance-ordered; concatenate preserving that order.
        var results = perProvider.SelectMany(list => list).ToList();
        if (results.Count == 0)
        {
            return null;
        }

        // Narrow to a requested machine when one is given and recognised: a retro tune shared across
        // computers (Spectrum vs Amstrad AY, C64 SID) then resolves to the asked-for version rather than
        // whichever provider happened to return it first. No match on that platform → null (the caller
        // reports it truthfully) rather than silently playing a different machine's version.
        if (!string.IsNullOrWhiteSpace(platform) && ComputerPlatformAliases.TryResolve(platform, out var wanted))
        {
            results = results.Where(r => r.Platform == wanted).ToList();
            if (results.Count == 0)
            {
                return null;
            }
        }

        // A track result carries its owning CollectionId; an album/collection result is its own id.
        var tracks = results.Where(r => r.CollectionId is not null).ToList();
        var normalizedQuery = Normalize(query);

        var best =
            tracks.FirstOrDefault(r => Normalize(r.Title) == normalizedQuery)
            ?? tracks.FirstOrDefault()
            ?? results[0];

        if (best.CollectionId is null)
        {
            // An album/collection: play it from the first track (no specific track id).
            return Guid.TryParse(best.Id, out var albumGuid) ? (albumGuid, null) : null;
        }

        return Guid.TryParse(best.CollectionId, out var trackCollectionGuid)
            ? (trackCollectionGuid, TrackId.Parse(best.Id))
            : null;
    }

    // Collapses text to lowercase letters and digits so a spoken title matches the indexed one despite
    // punctuation and case: "sweet child o mine" == "Sweet Child O' Mine".
    private static string Normalize(string text) =>
        new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    // Takes one result from each provider's list in turn (all first hits, then all seconds, …) so a
    // broad query surfaces a mix of sources rather than exhausting one before the next. Each provider's
    // own internal ordering is preserved within its slots.
    private static IEnumerable<RemoteSearchResult> InterleaveRoundRobin(IReadOnlyList<List<RemoteSearchResult>> lists)
    {
        for (var slot = 0;; slot++)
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