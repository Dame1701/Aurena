// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Album.Plugin.Data;
using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.Search;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Albums;

// Serves the grid's read side: streams the album summaries into the grid on a load request and answers
// search queries from the cache + persisted index. Split out of AlbumMediaLibrary so the read path (no
// writes, no scanner state) is one focused, directly-testable unit; the library keeps the bus
// subscriptions and scanner-state transitions and delegates the bodies here.
internal sealed class AlbumLibraryQueryService
{
    // Albums stream into the grid in batches; each batch is one UI-thread post + one ItemsRepeater
    // update, so a tiny batch means thousands of posts at large library sizes. Kept large enough to
    // slash that churn, small enough that the transient per-batch track set stays negligible.
    private const int BatchRetrieveCount = 250;
    private readonly AlbumCache _cache;
    private readonly ILogger<AlbumLibraryQueryService> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    // Seeded from config at startup, then kept current by UpdateSortPreferences so empty-search ordering
    // never depends on appsettings.json reload timing (which lags the in-VM sort change by the file
    // watcher).
    private volatile SortPreferences _sortPreferences;

    public AlbumLibraryQueryService(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ISearchService searchService,
        IMediaPoolService mediaPoolService,
        AlbumCache cache,
        IConfiguration configuration,
        ILogger<AlbumLibraryQueryService> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _messageBus = messageBus;
        _searchService = searchService;
        _mediaPoolService = mediaPoolService;
        _cache = cache;
        _logger = logger;
        _sortPreferences = new SortPreferences(
            AlbumSortKey.ParseMode(configuration["Album.Plugin:SortMode"]),
            bool.TryParse(configuration["Album.Plugin:SortDescending"], out var descending) && descending);
    }

    // Streams the track-less album summaries into the grid in batches. The search index is already built
    // (in StartAsync) so the grid load only ever streams summaries — no indexing happens here.
    public async Task LoadAsync()
    {
        var counter = 0;
        var retrievedBatch = new List<Models.Album>();
        var firstBatch = true;

        var (mode, descending) = ReadSortPreferences();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            var pools = (await _mediaPoolService.GetAllAsync())
                .ToDictionary(p => p.Id);

            await foreach (var album in albumRepository.GetAllAlbumSummariesAsyncEnumerable(mode, descending))
            {
                AttachPool(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    FlushBatch(retrievedBatch, firstBatch);
                    firstBatch = false;

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            // Always publish the initial batch — even when empty — so an emptied library resets the grid
            // instead of leaving stale tiles behind, and the grid tab gets a definite "load settled"
            // signal to drop its loading gate. (Mirrors RetroMediaLibrary.RequestItemsAsync.)
            if (retrievedBatch.Count > 0 || firstBatch)
            {
                FlushBatch(retrievedBatch, firstBatch);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan album media library");
        }
    }

    public async Task SearchAsync(string searchTerms)
    {
        if (string.IsNullOrEmpty(searchTerms))
        {
            var (mode, descending) = ReadSortPreferences();
            var ordered = AlbumSortKey.Order(_cache.Values, mode, descending).ToImmutableArray();
            _messageBus.Publish(new AlbumsAddedEvent(ordered, true, true));
            return;
        }

        var albumIds = _searchService.SearchAlbums(searchTerms);
        var albumResults = ImmutableArray.CreateBuilder<Models.AlbumSnapshot>();
        foreach (var albumId in albumIds)
        {
            if (_cache.TryGet(albumId, out var value))
            {
                albumResults.Add(value);
            }
        }

        _messageBus.Publish(new AlbumSearchResultsEvent(albumResults.ToImmutable()));

        // Tracks are no longer resident, so the matched track rows are fetched from the DB (bounded
        // by result count) and paired with their already-resident album summaries.
        var trackPairs = _searchService.SearchTracks(searchTerms).ToList();
        var trackResults = ImmutableArray.CreateBuilder<TrackSearchResult>(trackPairs.Count);

        if (trackPairs.Count > 0)
        {
            var tracks = await WithRepositoryAsync(repo =>
                repo.GetTracksByIdsAsync(trackPairs.Select(p => p.Item1).ToList()));
            var trackById = tracks.ToDictionary(t => t.Id);

            foreach (var (trackId, albumId) in trackPairs)
            {
                if (_cache.TryGet(albumId, out var album) && trackById.TryGetValue(trackId, out var track))
                {
                    trackResults.Add(new TrackSearchResult(track, album));
                }
            }
        }

        _messageBus.Publish(new TrackSearchResultsEvent(trackResults.ToImmutable()));
    }

    public void UpdateSortPreferences(string sortMode, bool descending)
    {
        _sortPreferences = new SortPreferences(AlbumSortKey.ParseMode(sortMode), descending);
    }

    // Caches the summaries and streams them into the grid. The stream is already track-less and the index
    // is built separately, so there is nothing to index or clear here.
    private void FlushBatch(List<Models.Album> batch, bool isInitialBatch)
    {
        // Freeze once at this publish boundary; the immutable snapshots feed both the resident cache and the
        // grid stream, so the live album never escapes the query service's lane.
        var snapshots = batch.Select(Models.AlbumSnapshot.From).ToImmutableArray();
        _cache.AddRange(snapshots);
        _messageBus.Publish(new AlbumsAddedEvent(snapshots, true, isInitialBatch));
    }

    private (AlbumSortMode Mode, bool Descending) ReadSortPreferences()
    {
        var prefs = _sortPreferences;
        return (prefs.Mode, prefs.Descending);
    }

    // Track FilePaths stay pool-relative; only attach the pool reference so consumers can resolve to
    // absolute on demand via IMediaPoolService.
    private static void AttachPool(Models.Album album, Dictionary<MediaPoolId, MediaPool> pools)
    {
        if (pools.TryGetValue(album.MediaPoolId, out var albumPool))
        {
            album.MediaPool = albumPool;
        }
    }

    // Scopes an IAlbumRepository for one read, mirroring the write-through pattern in MediaPoolService.
    // The repository never escapes the action, so the scope is safe to dispose the moment it completes.
    private async Task<T> WithRepositoryAsync<T>(Func<IAlbumRepository, Task<T>> action)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        return await action(repository);
    }

    private sealed record SortPreferences(AlbumSortMode Mode, bool Descending);
}