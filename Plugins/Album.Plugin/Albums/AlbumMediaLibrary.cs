// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Album.Plugin.Artwork;
using Album.Plugin.Data.Repository;
using Album.Plugin.MediaScan;
using Album.Plugin.Search;
using Album.Plugin.Tools.MergeAlbum;
using Album.Plugin.Events;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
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
    private readonly IPendingDeletesService _pendingDeletes;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly Lock _scanLock = new();
    private readonly ITrackScanService _scanner;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IAlbumTagWriter _tagWriter;
    private CancellationTokenSource _scanCts = new();
    private volatile ScannerState _state = ScannerState.Idle;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ITrackScanService scanner,
        IAlbumTagWriter tagWriter,
        IPendingDeletesService pendingDeletes,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _artworkService = artworkService;
        _searchService = searchService;
        _scanner = scanner;
        _tagWriter = tagWriter;
        _pendingDeletes = pendingDeletes;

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

    public List<string> Errors { get; } = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        await context.Database.MigrateAsync(cancellationToken);
        await _pendingDeletes.ProcessAsync();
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

        Errors.Clear();

        Task.Run(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
                var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

                var pools = await mediaPoolRepository.GetAllAsync();

                if (pools.Count == 0)
                {
                    Errors.Add("No media pools configured. Add a media pool in the Media Pools editor.");
                    State = ScannerState.Idle;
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
                        Errors.Add($"Media pool '{pool.Name}': directory not found at '{pool.RootPath}'");
                        continue;
                    }

                    await _scanner.ScanDirectoryAsync(albumRepository, pool, pool.RootPath, newAlbums, Errors,
                        album => Albums[album.Id] = album, token);
                }

                _messageBus.Publish(new MediaEngineFileScannedEvent(null));

                if (Errors.Count > 0)
                {
                    _logger.LogWarning("Scan completed with {ErrorCount} error(s)", Errors.Count);
                }
                else
                {
                    _logger.LogInformation("Scan completed — {AlbumCount} new album(s) added", newAlbums.Count);
                }

                _searchService.AddAlbumsToSearchIndex(newAlbums);
                _searchService.AddTracksToSearchIndex(newAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));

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

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            var pools = (await mediaPoolRepository.GetAllAsync())
                .ToDictionary(p => p.Id);

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                ResolvePaths(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAlbums(retrievedBatch);
                    _searchService.AddAlbumsToSearchIndex(retrievedBatch);
                    _searchService.AddTracksToSearchIndex(retrievedBatch.SelectMany(a => a.Tracks.Select(t => (t, a))));
                    _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch));

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAlbums(retrievedBatch);
                _searchService.AddAlbumsToSearchIndex(retrievedBatch);
                _searchService.AddTracksToSearchIndex(retrievedBatch.SelectMany(a => a.Tracks.Select(t => (t, a))));
                _messageBus.Publish(new AlbumsAddedEvent(retrievedBatch));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to scan album media library");
        }

        State = ScannerState.Idle;
    }

    private void SearchItems(MediaLibrarySearchItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            _messageBus.Publish(new AlbumsAddedEvent(Albums.Values.ToList()));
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
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

        var pool = await mediaPoolRepository.GetByIdAsync(e.PoolId);
        if (pool is null)
        {
            return;
        }

        var newAlbums = new List<Models.Album>();
        await _scanner.ScanDirectoryAsync(albumRepository, pool, e.OutputDirectory, newAlbums, Errors,
            album => Albums[album.Id] = album);
        _searchService.AddAlbumsToSearchIndex(newAlbums);
        _searchService.AddTracksToSearchIndex(newAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));

        foreach (var newAlbum in newAlbums)
        {
            await _artworkService.GetArtwork(newAlbum);
        }
    }

    private async Task OnAlbumMergeCompletedAsync(AlbumMergeCompletedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

        var pool = await mediaPoolRepository.GetByIdAsync(e.PoolId);
        if (pool is null)
        {
            return;
        }

        var newAlbums = new List<Models.Album>();
        await _scanner.ScanDirectoryAsync(albumRepository, pool, e.OutputDirectory, newAlbums, Errors,
            album => Albums[album.Id] = album);

        if (newAlbums.Count == 0)
        {
            return;
        }

        // newAlbums[0] is a stale snapshot from the first file scan (1 track). Resolve the
        // full album from the cache so artwork and search index use all tracks.
        var finalAlbum = Albums.TryGetValue(newAlbums[0].Id, out var cached) ? cached : newAlbums[0];
        _searchService.AddAlbumsToSearchIndex([finalAlbum]);
        _searchService.AddTracksToSearchIndex(finalAlbum.Tracks.Select(t => (t, finalAlbum)));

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
        _searchService.AddAlbumsToSearchIndex([e.Album]);
        _searchService.AddTracksToSearchIndex(e.Album.Tracks.Select(t => (t, e.Album)));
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
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();

            if (albumToRescan.MediaPoolId is null)
            {
                return;
            }

            var pool = await mediaPoolRepository.GetByIdAsync(albumToRescan.MediaPoolId.Value);
            if (pool is null)
            {
                return;
            }

            var trackDirs = albumToRescan.Tracks
                .Select(t => Path.GetDirectoryName(t.FilePath))
                .Where(d => d is not null)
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
                        currentRelativePaths.Add(Path.GetRelativePath(pool.RootPath, f));
                    }
                }
            }

            // Scan/add before pruning stale tracks so live tracks are never transiently missing
            // if the scan fails partway; the two sets are disjoint (gone vs present on disk).
            var newAlbums = new List<Models.Album>();
            foreach (var dir in trackDirs.Where(d => Directory.Exists(d!)))
            {
                await _scanner.ScanDirectoryAsync(albumRepository, pool, dir!, newAlbums, Errors,
                    album => Albums[album.Id] = album);
            }

            _searchService.AddAlbumsToSearchIndex(newAlbums);
            _searchService.AddTracksToSearchIndex(newAlbums.SelectMany(a => a.Tracks.Select(t => (t, a))));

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

            if (e.DeleteFiles && Directory.Exists(albumToDelete.DirectoryPath))
            {
                try
                {
                    Directory.Delete(albumToDelete.DirectoryPath, true);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "DeleteAlbum: failed to delete directory '{Path}'", albumToDelete.DirectoryPath);
                    _messageBus.Publish(new AlbumDeleteFailedEvent(albumToDelete.Id,
                        $"The album was removed from your library, but its files could not be deleted: {ex.Message}"));
                }
            }
        });
    }

    private static void ResolvePaths(Models.Album album, Dictionary<Guid, MediaPool> pools)
    {
        foreach (var track in album.Tracks)
        {
            if (track.MediaPoolId.HasValue && pools.TryGetValue(track.MediaPoolId.Value, out var pool))
            {
                track.FilePath = Path.Combine(pool.RootPath, track.FilePath);
            }
        }

        var firstPoolId = album.Tracks.FirstOrDefault(t => t.MediaPoolId.HasValue)?.MediaPoolId;
        if (firstPoolId.HasValue && pools.TryGetValue(firstPoolId.Value, out var albumPool))
        {
            album.MediaPool = albumPool;
        }
    }

    private void AddAlbums(params IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.TryAdd(album.Id, album);
        }
    }
}