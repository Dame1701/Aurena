// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Core.TypedIds;
using ModelContextProtocol.Server;

namespace Assistant.Plugin;

// Search + play: the tools that turn "play a classical track" into a real action. They reuse the
// existing command surface — search fans out over every plugin's IRemoteSearchProvider (the same seam
// Remote Web uses), play resolves the collection through the shared ITrackStore hydration path and
// announces the change on the bus via PublishTrackChange. Errors are returned as model-readable strings
// (not thrown): a bad ref is a recovery prompt the agent loop can act on, not a hard failure.
//
// play_tracks is the ordered-sequence sibling of play: "play A then B" is one intent, so it must be one
// tool call that builds one queue — two separate play calls would each replace the last, and only the
// final track would survive. A description could never make two replacing calls behave like a queue; the
// sequence has to be expressible in a single call, so the tool takes the whole ordered list.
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
        IEnumerable<IRemoteSearchProvider> providers,
        CancellationToken ct,
        // Last, with a default, so it is optional in the generated tool schema: the SDK marks any parameter
        // without a default value as required, and the model is told to omit this for a normal search. Left
        // required, the model's omission fails argument binding and surfaces as a bare "An error occurred".
        [Description("Optional target computer/machine to restrict retro results, e.g. \"Amstrad\", \"C64\", "
                     + "\"Spectrum\". Omit for a normal search.")]
        string? platform = null,
        [Description("Optional library/source to restrict to, e.g. \"Albums\", \"Subsonic\", \"Retro\", "
                     + "\"Podcasts\" — the source shown in {braces} on each result. Omit to search everything.")]
        string? source = null)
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
        // Stamp each result with the source it came from as the lists are gathered, so both the display and
        // any source filter below can tell a title's libraries apart without every provider setting it.
        var perProvider = await Task.WhenAll(
            providers.Select(async p =>
                (await p.SearchAsync(query, ct)).Select(r => r with
                {
                    Source = p.ProviderName
                }).ToList()));

        // A requested machine keeps only results on that platform (which drops every non-retro hit, since
        // those carry no platform) — exactly what "search for X on the C64" asks for.
        if (!string.IsNullOrWhiteSpace(platform) && ComputerPlatformAliases.TryResolve(platform, out var wanted))
        {
            perProvider = perProvider
                .Select(list => list.Where(r => r.Platform == wanted).ToList())
                .ToArray();
        }

        // A requested source keeps only that library's results — "search Subsonic for X", or the non-retro
        // library when a chiptune shares the title.
        if (!string.IsNullOrWhiteSpace(source))
        {
            perProvider = perProvider
                .Select(list => list.Where(r => MatchesSource(r, source)).ToList())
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
            // Show the source in braces so a same-title track can be steered to the right library.
            var origin = r.Source is null ? "" : $" {{{r.Source}}}";
            return $"{r.Type}: \"{r.Title}\"{artist}{from}{machine}{origin} — ref={reference}";
        });

        return string.Join("\n", lines);
    }

    [McpServerTool(Name = "play")]
    [Description("Plays a track. Pass the NAME of a song or album (e.g. \"Sweet Child O' Mine\") and the best "
                 + "match is found and played automatically — no need to search first. Alternatively pass an "
                 + "exact 'ref' token from a search_library result. Prefer passing the name directly. If the "
                 + "user names a computer or machine (\"HydroFool on the Amstrad\", \"the C64 version\"), pass "
                 + "that as 'platform' so the right version of a retro tune is chosen. When a title exists as "
                 + "both ordinary music and a retro chiptune, the ordinary (non-retro) one is chosen by "
                 + "default; pass source \"Retro\" for the chiptune, or another source name to force a "
                 + "particular library.")]
    public static async Task<string> Play(
        [Description("A song or album name to play, or a 'ref' token from a search_library result.")]
        string reference,
        IEnumerable<IRemoteSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        IMemoryMessageBus bus,
        CancellationToken ct,
        // Optional params last, each with a default, so they are optional in the generated tool schema (see
        // SearchLibrary): the SDK marks any parameter without a default value as required, and the model is
        // told to omit these — left required, an omission fails binding and shows only "An error occurred".
        [Description("Optional target computer/machine for retro tunes that exist on several systems, e.g. "
                     + "\"Amstrad\", \"C64\", \"Spectrum\". Omit for ordinary music.")]
        string? platform = null,
        [Description("Optional library/source to play from when a title exists in several, e.g. \"Albums\", "
                     + "\"Subsonic\", \"Retro\". Omit to let the player choose (preferring ordinary, "
                     + "non-retro music).")]
        string? source = null)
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
            var match = await ResolveBestMatchAsync(reference, platform, source, providers, ct);
            if (match is null)
            {
                if (!string.IsNullOrWhiteSpace(platform))
                {
                    return $"No {platform.Trim()} version of \"{reference}\" found.";
                }

                return string.IsNullOrWhiteSpace(source)
                    ? $"No music found for \"{reference}\"."
                    : $"No \"{reference}\" found in {source.Trim()}.";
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

    [McpServerTool(Name = "play_tracks")]
    [Description("Plays several specific tracks one after another as a single queue. Use this WHENEVER the user "
                 + "asks for more than one named song in order — \"play A then B\", \"play X, Y and Z\", \"queue "
                 + "these up\". Do NOT issue separate play calls for a sequence: each play replaces the last, so "
                 + "only the final one would be heard. Pass the tracks in the order they should play; each entry "
                 + "may carry its own platform/source, so \"HydroFool on the Amstrad then Bobby Bearing\" is one "
                 + "call with [{name:\"HydroFool\",platform:\"Amstrad\"},{name:\"Bobby Bearing\"}]. For a single "
                 + "track use 'play'; for a whole genre or artist mix use play_genre / play_artist.")]
    public static async Task<string> PlayTracks(
        [Description("The tracks to play, in order. Each has a required 'name' plus optional 'platform'/'source'.")]
        IReadOnlyList<PlayTrackRequest> tracks,
        IEnumerable<IRemoteSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        IMemoryMessageBus bus,
        CancellationToken ct)
    {
        if (tracks is null || tracks.Count == 0)
        {
            return "ERROR: provide at least one track name to play.";
        }

        // Resolve each entry to a single real track, preserving the requested order. An entry that resolves to
        // nothing is collected and reported rather than aborting the whole queue — one bad name shouldn't drop
        // the tracks that did resolve.
        var ordered = new List<ITrack>();
        var unresolved = new List<string>();
        foreach (var request in tracks)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                continue;
            }

            var track = await ResolveSingleTrackAsync(
                request.Name, request.Platform, request.Source, providers, trackStores, ct);
            if (track is null)
            {
                unresolved.Add(request.Name.Trim());
            }
            else
            {
                ordered.Add(track);
            }
        }

        if (ordered.Count == 0)
        {
            return $"None of those tracks could be found: {string.Join(", ", unresolved)}.";
        }

        // Announce and play the ephemeral queue exactly as the facet tools do (transient collection, empty
        // SourcePluginName, PublishTrackChange freezes it before the bus). FilePaths are filled lazily at load.
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Assistant queue",
            OrderedTracks = ordered
        };

        bus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        bus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, collection));
        bus.PublishTrackChange(collection, 0);

        var summary = $"Playing {ordered.Count} track{(ordered.Count == 1 ? "" : "s")} in order, "
                      + $"starting with \"{ordered[0].Name}\".";
        return unresolved.Count == 0
            ? summary
            : $"{summary} Couldn't find: {string.Join(", ", unresolved)}.";
    }

    // Resolves one named play request to a single track: the same free-text best-match + hydration path Play
    // uses, but returns just the one track (the named one, or an album's first) so play_tracks can string
    // several into a queue. Null when nothing matched, or the match no longer resolves to a playable track.
    private static async Task<ITrack?> ResolveSingleTrackAsync(
        string name, string? platform, string? source,
        IEnumerable<IRemoteSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        CancellationToken ct)
    {
        var match = await ResolveBestMatchAsync(name, platform, source, providers, ct);
        if (match is null)
        {
            return null;
        }

        var (collectionGuid, trackId) = match.Value;
        var collection = await ResolveCollectionAsync(collectionGuid, trackStores);
        if (collection is null)
        {
            return null;
        }

        return trackId is not null
            ? collection.OrderedTracks.FirstOrDefault(t => t.Id == trackId.Value)
            : collection.OrderedTracks.FirstOrDefault();
    }

    // Resolves a free-text play request to a specific (collection, track?) pair. Prefers the track whose
    // title matches the request — an exact match (ignoring case and punctuation) first, else the top-ranked
    // track result — so "play sweet child o mine" lands on that song rather than a same-word neighbour
    // ("Destiny's Child") or an album's first track. Falls back to the best non-track result (an album),
    // played from its first track. Returns null when nothing matched. Doing the pick here rather than in
    // the model keeps ref-selection out of the probabilistic core, where it proved unreliable.
    private static async Task<(Guid Collection, TrackId? Track)?> ResolveBestMatchAsync(
        string query, string? platform, string? source, IEnumerable<IRemoteSearchProvider> providers, CancellationToken ct)
    {
        // Stamp each result with the source it came from, so a requested source can be honoured and, absent
        // one, a non-retro version can be preferred over a same-title chiptune.
        var perProvider = await Task.WhenAll(
            providers.Select(async p =>
                (await p.SearchAsync(query, ct)).Select(r => r with
                {
                    Source = p.ProviderName
                }).ToList()));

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

        // Narrow to a requested source the same way: "the Subsonic one", "the retro version". No match in
        // that source → null, reported truthfully, rather than silently playing another library's version.
        if (!string.IsNullOrWhiteSpace(source))
        {
            results = results.Where(r => MatchesSource(r, source)).ToList();
            if (results.Count == 0)
            {
                return null;
            }
        }

        // A track result carries its owning CollectionId; an album/collection result is its own id.
        var tracks = results.Where(r => r.CollectionId is not null).ToList();
        var normalizedQuery = Normalize(query);

        // With neither a platform nor a source named, a bare title almost always means the ordinary
        // recording, not a chiptune cover — so break ties toward the non-retro (Platform-less) candidate.
        // An explicit platform/source has already narrowed the field, so the preference is a no-op there.
        var preferNonRetro = string.IsNullOrWhiteSpace(platform) && string.IsNullOrWhiteSpace(source);

        var best =
            Prefer(tracks.Where(r => Normalize(r.Title) == normalizedQuery), preferNonRetro)
            ?? Prefer(tracks, preferNonRetro)
            ?? Prefer(results, preferNonRetro)!;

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

    // A result belongs to a requested source when its stamped Source matches, ignoring case and surrounding
    // space — the source names ("Albums", "Retro", …) are short provider labels, matched as spoken.
    private static bool MatchesSource(RemoteSearchResult result, string source) =>
        string.Equals(result.Source, source.Trim(), StringComparison.OrdinalIgnoreCase);

    // Picks one result from a candidate list: the first non-retro (Platform-less) one when a non-retro
    // version is preferred and present, otherwise the first — preserving the providers' relevance order.
    // Null for an empty list, so the caller can fall through to the next tier.
    private static RemoteSearchResult? Prefer(IEnumerable<RemoteSearchResult> candidates, bool preferNonRetro)
    {
        var list = candidates.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        return preferNonRetro
            ? list.FirstOrDefault(r => r.Platform is null) ?? list[0]
            : list[0];
    }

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

    // One entry in a play_tracks sequence: a track name plus the same optional platform/source disambiguators
    // the single-track play tool takes, so each item can be steered independently ("HydroFool on the Amstrad"
    // then an ordinary "Bobby Bearing"). A record so the SDK generates an object schema — Name required (no
    // default), Platform/Source optional (defaulted, mirroring the AURMCP001 rule for scalar tool parameters).
    internal sealed record PlayTrackRequest(
        [Description("The song or album name to play, e.g. \"Bobby Bearing\".")]
        string Name,
        [Description("Optional target computer/machine for a retro tune on several systems, e.g. \"Amstrad\", "
                     + "\"C64\". Omit for ordinary music.")]
        string? Platform = null,
        [Description("Optional library/source when a title exists in several, e.g. \"Albums\", \"Retro\". Omit "
                     + "to let the player choose.")]
        string? Source = null);
}