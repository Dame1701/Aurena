// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Album.Plugin.Artwork;
using Album.Plugin.Data.Repository;
using Album.Plugin.Events;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Album.Plugin.Tools.MergeAlbum;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Album.Plugin.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Models = Album.Plugin.Data.Models;
using TrackSearchResult = Album.Plugin.Search.TrackSearchResult;

namespace Album.Plugin.Albums;

internal sealed class AlbumMediaLibrary : IHostedService
{
    private const int BatchRetrieveCount = 10;
    private readonly IArtworkService _artworkService;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPendingDeletesService _pendingDeletes;
    private readonly Lock _scanLock = new();
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IAlbumTagWriter _tagWriter;
    private CancellationTokenSource _scanCts = new();
    private volatile SortPreferences _sortPreferences;
    private volatile ScannerState _state = ScannerState.Idle;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ITrackScanService scanner,
        IAlbumTagWriter tagWriter,
        IPendingDeletesService pendingDeletes,
        IMediaPoolService mediaPoolService,
        IConfiguration configuration,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _sortPreferences = new SortPreferences(
            AlbumSortKey.ParseMode(configuration["Album.Plugin:SortMode"]),
            bool.TryParse(configuration["Album.Plugin:SortDescending"], out var descending) && descending);
        _artworkService = artworkService;
        _searchService = searchService;
        _scanner = scanner;
        _tagWriter = tagWriter;
        _pendingDeletes = pendingDeletes;
        _mediaPoolService = mediaPoolService;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaLibraryScanItemsEvent>(ScanItems).BindToApplicationLifetime();
        _messageBus.Subscribe<MediaLibrarySearchItemsEvent>(SearchItems).BindToApplicationLifetime();

        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum).BindToApplicationLifetime();
        _messageBus.Subscribe<DeleteAlbumRequestEvent>(DeleteAlbum).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(OnAlbumRipCompletedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AlbumMergeCompletedEvent>(OnAlbumMergeCompletedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<SaveTrackTagsRequestedEvent>(SaveTagsAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<TrackFingerprintedEvent>(OnTrackFingerprintedAsync).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumUpdatedEvent>(OnAlbumUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<AlbumSortChangedEvent>(OnSortChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<CancelLibraryScanEvent>(e =>
        {
            if (e.Id == Id)
            {
                Stop();
            }
        }).BindToApplicationLifetime();
    }

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    private ConcurrentDictionary<AlbumId, Models.Album> Albums { get; } = new();

    public ScannerState State
    {
        get => _state;
        set => _state = value;
    }

    public IReadOnlyList<string> Errors { get; private set; } = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        await context.Database.MigrateAsync(cancellationToken);

        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        await albumRepository.BackfillSortKeysAsync();

        await _pendingDeletes.ProcessAsync();

        // Prime the media-pool cache so later synchronous path resolution never blocks.
        await _mediaPoolService.GetAllAsync();

        _messageBus.Publish(new MediaLibraryRequestItemsEvent(Id));
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _scanCts.Cancel();
        return Task.CompletedTask;
    }

    public Models.Album? GetAlbum(AlbumId id)
    {
        return Albums.TryGetValue(id, out var album) ? album : null;
    }

    public void Stop()
    {
        if (State == ScannerState.Stopping || State == ScannerState.Idle)
        {
            return;
        }

        State = ScannerState.Stopping;
        _scanCts.Cancel();
    }

    private void ScanItems(MediaLibraryScanItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        CancellationToken token;
        lock (_scanLock)
        {
            if (State != ScannerState.Idle)
            {
                return;
            }

            State = ScannerState.ScanningMusic;
            _scanCts = new CancellationTokenSource();
            token = _scanCts.Token;
        }

        var errors = new List<string>();

        Task.Run(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

                var pools = await _mediaPoolService.GetAllAsync();

                if (pools.Count == 0)
                {
                    errors.Add("No media pools configured. Add a media pool in the Media Pools editor.");
                    return;
                }

                // Collect only newly-added albums so the search index receives only new entries —
                // avoids allocating a copy of the full Albums dictionary and adding duplicate
                // Lucene documents on rescan.
                var newAlbums = new List<Models.Album>();

                foreach (var pool in pools)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    if (!Directory.Exists(pool.RootPath))
                    {
                        errors.Add($"Media pool '{pool.Name}': directory not found at '{pool.RootPath}'");
                        continue;
                    }

                    await _scanner.ScanDirectoryAsync(albumRepository, pool, pool.RootPath, newAlbums, errors,
                        album => Albums[album.Id] = album, token);
                }

                _messageBus.Publish(new MediaEngineFileScannedEvent(null));

                if (errors.Count > 0)
                {
                    _logger.LogWarning("Scan completed with {ErrorCount} error(s)", errors.Count);
                }
                else
                {
                    _logger.LogInformation("Scan completed — {AlbumCount} new album(s) added", newAlbums.Count);
                }

                IndexAlbums(newAlbums);

                State = ScannerState.RetrievingArtwork;
                try
                {
                    await _artworkService.RetrieveAllArtwork(cancellationToken: token);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Artwork retrieval failed");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Media scan failed unexpectedly");
            }
            finally
            {
                Errors = errors;
                State = ScannerState.Idle;
            }
        }, token);
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        State = ScannerState.LoadingAlbumsFromDb;

        var counter = 0;
        var retrievedBatch = new List<Models.Album>();
        var firstBatch = true;

        var (mode, descending) = ReadSortPreferences();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            await albumRepository.BackfillSortKeysAsync();

            var pools = (await _mediaPoolService.GetAllAsync())
                .ToDictionary(p => p.Id);

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable(mode, descending))
            {
                AttachPool(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAlbums(retrievedBatch);
                    IndexAlbums(retrievedBatch);
                    _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch, PreSorted: true, IsInitialBatch: firstBatch));
                    firstBatch = false;

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAlbums(retrievedBatch);
                IndexAlbums(retrievedBatch);
                _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch, PreSorted: true, IsInitialBatch: firstBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan album media library");
        }

        State = ScannerState.Idle;
    }

    // Seeded from config at startup, then kept current by OnSortChanged so empty-search ordering never
    // depends on appsettings.json reload timing (which lags the in-VM sort change by the file watcher).
    private (AlbumSortMode Mode, bool Descending) ReadSortPreferences()
    {
        var prefs = _sortPreferences;
        return (prefs.Mode, prefs.Descending);
    }

    private void OnSortChanged(AlbumSortChangedEvent e)
    {
        _sortPreferences = new SortPreferences(AlbumSortKey.ParseMode(e.SortMode), e.SortDescending);
    }

    private void SearchItems(MediaLibrarySearchItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            var (mode, descending) = ReadSortPreferences();
            var ordered = AlbumSortKey.Order(Albums.Values, mode, descending).ToList();
            _messageBus.Publish(new AlbumsAddedEvent(ordered, PreSorted: true, IsInitialBatch: true));
            return;
        }

        var albumIds = _searchService.SearchAlbums(e.SearchTerms);
        var albumResults = new List<Models.Album>();
        foreach (var albumId in albumIds)
        {
            if (Albums.TryGetValue(albumId, out var value))
            {
                albumResults.Add(value);
            }
        }

        _messageBus.Publish(new AlbumSearchResultsEvent(albumResults));

        var trackPairs = _searchService.SearchTracks(e.SearchTerms);
        var trackResults = new List<TrackSearchResult>();
        foreach (var (trackId, albumId) in trackPairs)
        {
            if (!Albums.TryGetValue(albumId, out var album))
            {
                continue;
            }

            var track = album.Tracks.FirstOrDefault(t => t.Id == trackId);
            if (track is not null)
            {
                trackResults.Add(new TrackSearchResult(track, album));
            }
        }

        _messageBus.Publish(new TrackSearchResultsEvent(trackResults));
    }

    private async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        var pool = _mediaPoolService.GetById(e.PoolId);
        if (pool is null)
        {
            return;
        }

        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        await _scanner.ScanDirectoryAsync(albumRepository, pool, e.OutputDirectory, newAlbums, errors,
            album => Albums[album.Id] = album);
        LogScanErrors(errors, e.OutputDirectory);
        IndexAlbums(newAlbums);

        foreach (var newAlbum in newAlbums)
        {
            await _artworkService.GetArtwork(newAlbum);
        }
    }

    private async Task OnAlbumMergeCompletedAsync(AlbumMergeCompletedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

        var pool = _mediaPoolService.GetById(e.PoolId);
        if (pool is null)
        {
            return;
        }

        var newAlbums = new List<Models.Album>();
        var errors = new List<string>();
        await _scanner.ScanDirectoryAsync(albumRepository, pool, e.OutputDirectory, newAlbums, errors,
            album => Albums[album.Id] = album);
        LogScanErrors(errors, e.OutputDirectory);

        if (newAlbums.Count == 0)
        {
            return;
        }

        // newAlbums[0] is a stale snapshot from the first file scan (1 track). Resolve the
        // full album from the cache so artwork and search index use all tracks.
        var finalAlbum = Albums.TryGetValue(newAlbums[0].Id, out var cached) ? cached : newAlbums[0];
        IndexAlbums(finalAlbum);

        await _artworkService.GetArtwork(finalAlbum);

        _messageBus.Publish(new MediaBrowserTrackCollectionChangedEvent(finalAlbum));
        _messageBus.Publish(new MediaBrowserViewChangedEvent(MediaBrowserViewType.Tracks));
    }

    private async Task OnTrackFingerprintedAsync(TrackFingerprintedEvent e)
    {
        var track = Albums.Values
            .SelectMany(a => a.Tracks)
            .FirstOrDefault(t => t.FilePath == e.FilePath);

        if (track is null)
        {
            return;
        }

        track.MbRecordingId = e.MbRecordingId;

        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        await albumRepository.UpdateTrackMbRecordingIdAsync(track.Id, e.MbRecordingId);
    }

    private void OnAlbumUpdated(AlbumUpdatedEvent e)
    {
        IndexAlbums(e.Album);
    }

    private async Task SaveTagsAsync(SaveTrackTagsRequestedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        await _tagWriter.SaveTagsAsync(e, albumRepository);
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToRescan))
        {
            _logger.LogWarning("RescanAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();

            if (albumToRescan.MediaPoolId is null)
            {
                return;
            }

            var pool = _mediaPoolService.GetById(albumToRescan.MediaPoolId.Value);
            if (pool is null)
            {
                return;
            }

            // TODO why are we doing this? We should have a media directory and mediapool Id in the albums table
            var trackDirs = albumToRescan.Tracks
                .Select(t => pool.ToAbsolute(Path.GetDirectoryName(t.FilePath)!))
                .Distinct()
                .ToList();

            var currentRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dir in trackDirs)
            {
                if (!Directory.Exists(dir))
                {
                    continue;
                }

                foreach (var f in Directory.GetFiles(dir))
                {
                    if (FileTypes.IsSupportedFile(f) && !FileTypes.IsArtworkFile(f))
                    {
                        currentRelativePaths.Add(pool.ToRelative(f));
                    }
                }
            }

            // Scan/add before pruning stale tracks so live tracks are never transiently missing
            // if the scan fails partway; the two sets are disjoint (gone vs present on disk).
            var newAlbums = new List<Models.Album>();
            var errors = new List<string>();
            foreach (var dir in trackDirs.Where(Directory.Exists))
            {
                await _scanner.ScanDirectoryAsync(albumRepository, pool, dir, newAlbums, errors,
                    album => Albums[album.Id] = album);
            }

            LogScanErrors(errors, albumToRescan.DirectoryPath);
            IndexAlbums(newAlbums);

            var removedIds = await albumRepository.RemoveStaleTracksAsync(albumToRescan.Id, currentRelativePaths);
            if (removedIds.Count > 0)
            {
                _messageBus.Publish(new TracksRemovedEvent(removedIds.ToArray()));
            }
        });
    }

    private void DeleteAlbum(DeleteAlbumRequestEvent e)
    {
        if (!Albums.TryGetValue(e.Id, out var albumToDelete))
        {
            _logger.LogWarning("DeleteAlbum: album {Id} not found in cache", e.Id);
            return;
        }

        Task.Run(async () =>
        {
            // DB-first: removing the library entry is the atomic step. If the optional file
            // delete then fails we are left with orphaned files (harmless, recoverable) rather
            // than a ghost album row pointing at missing files.
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            await albumRepository.DeleteAlbumAsync(albumToDelete.Id);
            Albums.TryRemove(e.Id, out _);
            _messageBus.Publish(new AlbumRemovedEvent(albumToDelete.Id));

            var albumDir = albumToDelete.MediaPoolId is { } poolId
                ? _mediaPoolService.Resolve(poolId, albumToDelete.DirectoryPath)
                : albumToDelete.DirectoryPath;

            // Safety: only ever delete a fully-resolved absolute path. A relative path here
            // would mean resolution failed, and deleting it would target the process CWD.
            if (e.DeleteFiles && Path.IsPathRooted(albumDir) && Directory.Exists(albumDir))
            {
                try
                {
                    Directory.Delete(albumDir, true);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "DeleteAlbum: failed to delete directory '{Path}'", albumDir);
                    _messageBus.Publish(new AlbumDeleteFailedEvent(albumToDelete.Id,
                        $"The album was removed from your library, but its files could not be deleted: {ex.Message}"));
                }
            }
        });
    }

    // Track FilePaths stay pool-relative; only attach the pool reference so consumers can
    // resolve to absolute on demand via IMediaPoolService.
    private static void AttachPool(Models.Album album, Dictionary<MediaPoolId, MediaPool> pools)
    {
        var firstPoolId = album.Tracks.FirstOrDefault()?.MediaPoolId;
        if (firstPoolId.HasValue && pools.TryGetValue(firstPoolId.Value, out var albumPool))
        {
            album.MediaPool = albumPool;
        }
    }

    private void LogScanErrors(IReadOnlyCollection<string> errors, string context)
    {
        if (errors.Count > 0)
        {
            _logger.LogWarning("Scan of '{Context}' completed with {ErrorCount} error(s)", context, errors.Count);
        }
    }

    private void AddAlbums(params IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.TryAdd(album.Id, album);
        }
    }

    private void IndexAlbums(params IEnumerable<Models.Album> albums)
    {
        var list = albums.ToList();
        _searchService.AddAlbumsToSearchIndex(list);
        _searchService.AddTracksToSearchIndex(list.SelectMany(a => a.Tracks.Select(t => (t, a))));
    }

    private sealed record SortPreferences(AlbumSortMode Mode, bool Descending);
}