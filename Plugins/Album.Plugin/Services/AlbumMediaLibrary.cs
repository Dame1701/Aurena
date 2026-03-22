// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Album.Plugin.Events;
using Album.Plugin.Extensions;
using Album.Plugin.Models;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.Infrastructure.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using File = TagLib.File;

namespace Album.Plugin.Services;

internal sealed class AlbumMediaLibrary : IHostedService
{
    private const int BatchRetrieveCount = 10;
    private readonly IArtworkService _artworkService;
    private readonly ILogger<AlbumMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISearchService _searchService;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private bool _stopRequested;

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService,
        ILogger<AlbumMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.Subscribe<MediaLibraryScanItemsEvent>(ScanItems);
        _messageBus.Subscribe<MediaLibrarySearchItemsEvent>(SearchItems);

        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum);
        _messageBus.SubscribeAsync<AlbumRipCompletedEvent>(OnAlbumRipCompletedAsync);

        _artworkService = artworkService;
        _searchService = searchService;
    }

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;

    private ConcurrentDictionary<AlbumId, Models.Album> Albums { get; } = new();

    public ScannerState State { get; set; } = ScannerState.Idle;

    public List<string> Errors { get; } = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AlbumContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Models.Album GetAlbum(AlbumId id)
    {
        return Albums[id];
    }

    public void Stop()
    {
        if (_stopRequested) return;
        _stopRequested = true;
        State = ScannerState.Stopping;
    }

    private void ScanItems(MediaLibraryScanItemsEvent e)
    {
        if (e.Id != Id) return;
        if (State != ScannerState.Idle) return;

        _stopRequested = false;
        Errors.Clear();

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<MediaPoolRepository>();

            var pools = await mediaPoolRepository.GetAllAsync();

            if (pools.Count == 0)
            {
                Errors.Add("No media pools configured. Add a media pool in the Media Pools editor.");
                return;
            }

            foreach (var pool in pools)
            {
                if (_stopRequested) return;

                if (!Directory.Exists(pool.RootPath))
                {
                    Errors.Add($"Media pool '{pool.Name}': directory not found at '{pool.RootPath}'");
                    continue;
                }

                await ScanDirectory(albumRepository, pool, pool.RootPath);
            }

            _messageBus.Publish(new MediaEngineFileScannedEvent(null));

            _searchService.AddAlbumsToSearchIndex(Albums.Values.ToList());

            State = ScannerState.RetrievingArtwork;
            await _artworkService.RetrieveAllArtwork();

            State = ScannerState.Idle;
        });
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id) return;

        State = ScannerState.LoadingAlbumsFromDb;

        var counter = 0;
        var retrievedBatch = new List<Models.Album>();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<MediaPoolRepository>();

            var pools = (await mediaPoolRepository.GetAllAsync())
                .ToDictionary(p => p.Id);

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                ResolvePaths(album, pools);

                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAlbums(retrievedBatch);
                    _searchService.AddAlbumsToSearchIndex(retrievedBatch);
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
        if (e.Id != Id) return;
        if (State != ScannerState.Idle) return;

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            _messageBus.Publish(new AlbumsAddedEvent(Albums.Values.ToList()));
            return;
        }

        var albumIds = _searchService.SearchAlbums(e.SearchTerms);
        if (albumIds.Count > 0)
        {
            var albums = new List<Models.Album>();
            foreach (var albumId in albumIds)
            {
                if (Albums.TryGetValue(albumId, out var value))
                {
                    albums.Add(value);
                }
            }

            _messageBus.Publish(new AlbumsAddedEvent(albums));
        }
    }

    private async Task ScanDirectory(AlbumRepository albumRepository, MediaPool pool, string absolutePath)
    {
        if (_stopRequested) return;

        foreach (var filePath in Directory.GetFiles(absolutePath))
        {
            if (_stopRequested) return;

            try
            {
                await ProcessFile(albumRepository, pool, filePath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error processing file '{filePath}': {ex.Message}");
            }
        }

        foreach (var directoryPath in Directory.GetDirectories(absolutePath))
        {
            if (_stopRequested) return;

            try
            {
                await ScanDirectory(albumRepository, pool, directoryPath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
            }
        }
    }

    private async Task ProcessFile(AlbumRepository albumRepository, MediaPool pool, string filePath)
    {
        if (!FileTypes.IsSupportedFile(filePath)) return;

        var fileInfo = new FileInfo(filePath);

        if (FileTypes.IsArtworkFile(filePath))
        {
            if (fileInfo.Directory is not null)
            {
                // Key uses relative path to match album.DirectoryPath stored in DB
                var relDir = Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName);
                _artworkService.AddArtworkPath(relDir, fileInfo.FullName);
            }
            return;
        }

        _messageBus.Publish(new MediaEngineFileScannedEvent(filePath));

        var albumName = "Unknown";
        var artistName = "Unknown";
        uint year = 0;
        uint disc = 1;

        if (fileInfo.Directory is not null)
        {
            albumName = fileInfo.Directory.Name;
        }

        var track = new Track(fileInfo.Name); // filename only — relative path

        var mediaFileMetadata = File.Create(filePath);
        if (mediaFileMetadata is not null)
        {
            if (mediaFileMetadata.Tag.Album is not null)
            {
                albumName = mediaFileMetadata.Tag.Album;
            }

            year = mediaFileMetadata.Tag.Year;
            disc = mediaFileMetadata.Tag.Disc;

            artistName = mediaFileMetadata.Tag.GetLikelyArtist();
            track.Name = mediaFileMetadata.Tag.Title;
            track.Index = (int)mediaFileMetadata.Tag.Track;
            track.Duration = mediaFileMetadata.Properties.Duration;
        }

        track.Name ??= fileInfo.Name.Replace(fileInfo.Extension, string.Empty);

        // DirectoryPath stored relative to pool root
        var relativeDir = fileInfo.Directory is not null
            ? Path.GetRelativePath(pool.RootPath, fileInfo.Directory.FullName)
            : string.Empty;

        var added = false;

        var album = await albumRepository.FindAlbumByNameInPoolAsync(albumName, pool.Id);
        if (album is null)
        {
            album = new Models.Album(albumName, artistName, disc, year, relativeDir)
            {
                MediaPoolId = pool.Id
            };

            var absoluteDir = Path.Combine(pool.RootPath, relativeDir);
            var artworkPath = FileTypes.CreateArtworkFilename(absoluteDir);
            if (System.IO.File.Exists(artworkPath))
            {
                album.ArtworkPath = artworkPath; // stored as absolute — artwork is a specific file location
            }

            added = true;
        }

        album.Disc = disc;
        album.Year = year;
        album.DirectoryPath = relativeDir;

        var existingTrack = album.Tracks.FirstOrDefault(t => t.Name == track.Name);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }

        await albumRepository.AddOrUpdateAsync(album);

        // Resolve paths in memory so that events carry absolute paths for immediate playback.
        // The DB retains relative paths; this only affects the in-memory object.
        var resolvedDir = Path.Combine(pool.RootPath, relativeDir);
        album.DirectoryPath = resolvedDir;
        foreach (var t in album.Tracks)
        {
            if (!Path.IsPathRooted(t.FilePath))
                t.FilePath = Path.Combine(resolvedDir, t.FilePath);
        }

        Albums[album.Id] = album;

        if (added)
        {
            _messageBus.Publish(new AlbumAddedEvent(album));
        }
        else
        {
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private async Task OnAlbumRipCompletedAsync(AlbumRipCompletedEvent e)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
        var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<MediaPoolRepository>();

        var pool = await mediaPoolRepository.GetByIdAsync(e.PoolId);
        if (pool is null) return;

        await ScanDirectory(albumRepository, pool, e.OutputDirectory);

        // Find the album we just added and retrieve its artwork
        var relDir = Path.GetRelativePath(pool.RootPath, e.OutputDirectory);
        var newAlbum = await albumRepository.FindAlbumByDirectoryAsync(relDir, e.PoolId);
        if (newAlbum is not null)
        {
            newAlbum.DirectoryPath = e.OutputDirectory; // resolve to absolute for artwork lookup
            await _artworkService.GetArtwork(newAlbum);
        }
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        var albumToRescan = Albums[e.Id];
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            var mediaPoolRepository = scope.ServiceProvider.GetRequiredService<MediaPoolRepository>();

            if (albumToRescan.MediaPoolId is null) return;

            var pool = await mediaPoolRepository.GetByIdAsync(albumToRescan.MediaPoolId.Value);
            if (pool is null) return;

            // albumToRescan.DirectoryPath is already resolved to absolute in memory
            await ScanDirectory(albumRepository, pool, albumToRescan.DirectoryPath);
            _messageBus.Publish(new AlbumUpdatedEvent(albumToRescan));
        });
    }

    /// <summary>
    /// Resolves relative stored paths to absolute paths using the album's pool.
    /// Safe to call on AsNoTracking entities — EF won't see the changes.
    /// </summary>
    private static void ResolvePaths(Models.Album album, Dictionary<Guid, MediaPool> pools)
    {
        if (album.MediaPoolId is null || !pools.TryGetValue(album.MediaPoolId.Value, out var pool))
        {
            return;
        }

        var absoluteDir = Path.Combine(pool.RootPath, album.DirectoryPath);

        foreach (var track in album.Tracks)
        {
            track.FilePath = Path.Combine(absoluteDir, track.FilePath);
        }

        album.DirectoryPath = absoluteDir;
    }

    private void AddAlbums(params IEnumerable<Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.TryAdd(album.Id, album);
        }
    }
}
