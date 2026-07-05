// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using ModelContextProtocol.Server;

namespace Assistant.Plugin;

// Play-by-facet tools: browse and play the library by genre or artist rather than by a named song/album.
// These read the kernel track-facet index through ITrackFacetReader (the same read seam the smart-playlist
// engine uses), turn a facet match into a loose set of (SourceId, TrackId) keys, resolve those to real
// tracks through each source's ITrackSource, and play the set as an ephemeral, unsaved queue. Kept separate
// from LibraryTools' search/play (which act on named items) so each tool has one clear intent for the model
// to route on.
[McpServerToolType]
internal sealed class DiscoveryTools
{
    [McpServerTool(Name = "browse_genres")]
    [Description("Lists the music genres available in the library, alphabetically. Use this to discover what "
                 + "styles can be played before calling play_genre.")]
    public static async Task<string> BrowseGenres(ITrackFacetReader reader, CancellationToken ct)
    {
        // Materialize synchronously inside the reader scope: these are small facet reads and SQLite executes
        // them synchronously regardless, so this keeps the slim plugin free of an EF Core reference (the
        // async operators live in Microsoft.EntityFrameworkCore; ToList is System.Linq over the IQueryable).
        var genres = await reader.ReadAsync((sources, token) =>
            Task.FromResult(sources.Genres
                .Select(g => g.Genre)
                .Distinct()
                .OrderBy(g => g)
                .ToList()), ct);

        return genres.Count == 0
            ? "No genres are tagged in the library yet."
            : string.Join("\n", genres);
    }

    [McpServerTool(Name = "play_genre")]
    [Description("Plays a mix of tracks of a given musical style or genre — e.g. \"jazz\", \"classical\", "
                 + "\"rock\". Use this when the user asks for a kind/style of music rather than a specific song "
                 + "or artist. The match is loose (\"jazz\" also catches \"Vocal Jazz\", \"Acid Jazz\") and the "
                 + "selection is shuffled. Call browse_genres first if unsure what genres exist.")]
    public static Task<string> PlayGenre(
        [Description("A musical genre or style, e.g. \"jazz\", \"classical\", \"80s pop\".")]
        string genre,
        ITrackFacetReader reader,
        IEnumerable<ITrackSource> trackSources,
        IMemoryMessageBus bus,
        AssistantSettings settings,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(genre))
        {
            return Task.FromResult("ERROR: provide a genre, e.g. \"jazz\" or \"classical\".");
        }

        var term = genre.Trim().ToLowerInvariant();

        return PlayFacetSetAsync(
            genre.Trim(),
            (sources, token) =>
            {
                // Substring, case-insensitive: "jazz" catches Jazz / Vocal Jazz / Acid Jazz. Distinct keys
                // because a track carrying two matching genres would otherwise appear twice.
                var rows = sources.Genres
                    .Where(g => g.Genre.ToLower().Contains(term))
                    .Select(g => new
                    {
                        g.SourceId,
                        g.TrackId
                    })
                    .Distinct()
                    .ToList();

                return Task.FromResult((IReadOnlyList<FacetTrackKey>)rows
                    .ConvertAll(r => new FacetTrackKey(r.SourceId, r.TrackId)));
            },
            $"No tracks found for the genre \"{genre.Trim()}\". Try browse_genres to see what's available.",
            reader, trackSources, bus, settings, ct);
    }

    [McpServerTool(Name = "play_artist")]
    [Description("Plays a shuffled mix of tracks by a given artist or band — e.g. \"Pink Floyd\", \"Miles "
                 + "Davis\". Use this when the user asks for an artist's music in general (\"play some Pink "
                 + "Floyd\", \"Pink Floyd songs\") rather than one specific named song. The match is loose, so "
                 + "part of a name works.")]
    public static Task<string> PlayArtist(
        [Description("An artist or band name, e.g. \"Pink Floyd\", \"Miles Davis\".")]
        string artist,
        ITrackFacetReader reader,
        IEnumerable<ITrackSource> trackSources,
        IMemoryMessageBus bus,
        AssistantSettings settings,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(artist))
        {
            return Task.FromResult("ERROR: provide an artist name, e.g. \"Pink Floyd\".");
        }

        var term = artist.Trim().ToLowerInvariant();

        return PlayFacetSetAsync(
            artist.Trim(),
            (sources, token) =>
            {
                // ArtistName is a column on the facet row, so artist filtering is the same shape as genre —
                // substring, case-insensitive ("floyd" catches "Pink Floyd"). Keys are already one-per-track.
                var rows = sources.Tracks
                    .Where(t => t.ArtistName.ToLower().Contains(term))
                    .Select(t => new
                    {
                        t.SourceId,
                        t.TrackId
                    })
                    .ToList();

                return Task.FromResult((IReadOnlyList<FacetTrackKey>)rows
                    .ConvertAll(r => new FacetTrackKey(r.SourceId, r.TrackId)));
            },
            $"No tracks found by \"{artist.Trim()}\".",
            reader, trackSources, bus, settings, ct);
    }

    // The shared "facet match → play as an ephemeral queue" path, factored out so play_genre and
    // play_artist differ only in their key selector. Reads the matching (SourceId, TrackId) keys through the
    // reader, shuffles and caps them, resolves each source's ids to real tracks in one batched call, and
    // publishes a transient TrackCollection as the now-playing queue — no persistence. The collection has an
    // empty SourcePluginName by design: there is no browsable view to navigate back to, and BackToAlbum
    // no-ops safely on empty. FilePaths are filled in lazily by AudioPlayService.EnsurePlayableAsync at load,
    // exactly as for playlists, so the loose keys need not carry paths.
    private static async Task<string> PlayFacetSetAsync(
        string collectionName,
        Func<ITrackFacetSources, CancellationToken, Task<IReadOnlyList<FacetTrackKey>>> selectKeys,
        string emptyMessage,
        ITrackFacetReader reader,
        IEnumerable<ITrackSource> trackSources,
        IMemoryMessageBus bus,
        AssistantSettings settings,
        CancellationToken ct)
    {
        var keys = await reader.ReadAsync(selectKeys, ct);
        if (keys.Count == 0)
        {
            return emptyMessage;
        }

        // Shuffle first, then cap to the user-configured limit: a broad facet gives a varied, bounded queue
        // that differs each play. Guard against a non-positive configured value so a bad setting can't empty
        // the queue.
        var limit = Math.Max(1, settings.TrackLimit);
        var picked = keys.OrderBy(_ => Random.Shared.Next()).Take(limit).ToList();

        // Resolve per source in one batched call each (ResolveManyAsync returns unordered and may drop
        // unresolvable ids), then reassemble in the shuffled order the user will hear.
        var sourcesById = trackSources.ToDictionary(s => s.SourceId);
        var resolved = new Dictionary<FacetTrackKey, ITrack>();

        foreach (var group in picked.GroupBy(k => k.SourceId))
        {
            if (!sourcesById.TryGetValue(group.Key, out var source))
            {
                continue;
            }

            var ids = group.Select(k => k.TrackId.ToString()).ToList();
            foreach (var track in await source.ResolveManyAsync(ids))
            {
                resolved[new FacetTrackKey(track.SourceId, track.Id)] = track;
            }
        }

        var ordered = picked
            .Select(k => resolved.GetValueOrDefault(k))
            .Where(t => t is not null)
            .Select(t => t!)
            .ToList();

        if (ordered.Count == 0)
        {
            return $"Found matches for \"{collectionName}\" but none could be played right now.";
        }

        // Announce the ephemeral collection to the UI (so the user sees what started), then the track change.
        // PublishTrackChange freezes the live collection into an immutable snapshot before it goes on the bus.
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = collectionName,
            OrderedTracks = ordered
        };

        bus.Publish(new MediaBrowserTrackCollectionChangedEvent(collection));
        bus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks, collection));
        bus.PublishTrackChange(collection, 0);

        return $"Playing {ordered.Count} tracks for \"{collectionName}\", starting with \"{ordered[0].Name}\".";
    }

    // A loose track reference from the facet index — the (source, track) key a facet query yields before the
    // owning tracks are resolved. A record struct so it works as a dictionary key for order reassembly.
    private readonly record struct FacetTrackKey(SourceId SourceId, TrackId TrackId);
}