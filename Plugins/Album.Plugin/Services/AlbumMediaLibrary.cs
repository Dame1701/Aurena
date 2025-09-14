// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Album.Plugin.Extensions;
using Album.Plugin.Repository;
using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Album.Plugin.Services;

internal sealed class AlbumMediaLibrary : IHostedService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IArtworkService _artworkService;
    private readonly ISearchService _searchService;

    private const int BatchRetrieveCount = 10;
    private bool _stopRequested;

    public MediaLibraryId Id => MediaLibraryIds.AlbumMediaLibraryId;
    
    private Dictionary<AlbumId, Audora.Core.Models.Album> Albums { get; } = [];

    public string DirectoryPath { get; private set; } = string.Empty;

    public ScannerState State { get; set; } = ScannerState.Idle;

    public List<string> Errors { get; } = [];

    public AlbumMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IArtworkService artworkService,
        ISearchService searchService)
    {
        _serviceScopeFactory = serviceScopeFactory;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.Subscribe<MediaLibraryScanItemsEvent>(ScanItems);
        _messageBus.Subscribe<MediaLibrarySearchItemsEvent>(SearchItems);

        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum);

        _artworkService = artworkService;
        _searchService = searchService;
    }

    public Audora.Core.Models.Album GetAlbum(AlbumId id)
    {
        return Albums[id];
    }
    
    public void Stop()
    {
        if (_stopRequested)
        {
            return;
        }

        _stopRequested = true;
        State = ScannerState.Stopping;
    }

    private void ScanItems(MediaLibraryScanItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }
        
        DirectoryPath = e.Path;
        
        if (State != ScannerState.Idle)
        {
            return;
        }

        _stopRequested = false;
        Errors.Clear();

        if (!Directory.Exists(DirectoryPath))
        {
            Errors.Add($"Could not find {DirectoryPath}");
            return;
        }

        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            
            await ScanDirectory(albumRepository, DirectoryPath);
            _messageBus.Publish(new MediaEngineFileScannedEvent(null));

            State = ScannerState.RetrievingArtwork;
            await _artworkService.RetrieveAllArtwork();

            State = ScannerState.Idle;
        });
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }
        
        State = ScannerState.LoadingAlbumsFromDb;

        var counter = 0;
        var retrievedBatch = new List<Audora.Core.Models.Album>();

        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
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
            Debug.WriteLine(ex);
        }

        State = ScannerState.Idle;
    }

    private void SearchItems(MediaLibrarySearchItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }
        
        if (State != ScannerState.Idle)
        {
            return;
        }

        if (string.IsNullOrEmpty(e.SearchTerms))
        {
            _messageBus.Publish(new AlbumsAddedEvent(Albums.Values.ToList()));
            return;
        }

        var albumIds = _searchService.SearchAlbums(e.SearchTerms);
        if (albumIds.Count > 0)
        {
            var albums = new List<Audora.Core.Models.Album>();
            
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
    
    private async Task ScanDirectory(AlbumRepository albumRepository, string path)
    {
        if (_stopRequested)
        {
            return;
        }

        foreach (var filePath in Directory.GetFiles(path))
        {
            if (_stopRequested)
            {
                return;
            }

            try
            {
                await ProcessFile(albumRepository, filePath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error processing file '{filePath}': {ex.Message}");
            }
        }

        foreach (var directoryPath in Directory.GetDirectories(path))
        {
            if (_stopRequested)
            {
                return;
            }

            try
            {
                await ScanDirectory(albumRepository, directoryPath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
            }
        }
    }

    private async Task ProcessFile(AlbumRepository albumRepository, string filePath)
    {
        if (!FileTypes.IsSupportedFile(filePath))
        {
            return;
        }

        var fileInfo = new FileInfo(filePath);

        if (FileTypes.IsArtworkFile(filePath))
        {
            if (fileInfo.Directory is not null)
            {
                _artworkService.AddArtworkPath(fileInfo.Directory.FullName, fileInfo.FullName);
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

        var track = new Track(filePath);

        var mediaFileMetadata = TagLib.File.Create(filePath);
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

        var added = false;
        
        var album = await albumRepository.FindAlbumByNameAsync(albumName);
        if (album is null)
        {
            album = new Audora.Core.Models.Album(
                albumName,
                artistName,
                disc,
                year,
                fileInfo.Directory != null ? fileInfo.Directory.FullName : "Unknown");

            var artworkPath = album.GenerateArtworkPath();
            if (File.Exists(artworkPath))
            {
                album.ArtworkPath = album.GenerateArtworkPath();
            }

            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        var existingTrack = album.Tracks.FirstOrDefault(t => t.Name == track.Name);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }

        await albumRepository.AddOrUpdateAsync(album);

        if (added)
        {
            _messageBus.Publish(new AlbumAddedEvent(album));
        }
        else
        {
            _messageBus.Publish(new AlbumUpdatedEvent(album));
        }
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        var albumToRescan = Albums[e.Id];
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var albumRepository = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            
            await ScanDirectory(albumRepository, albumToRescan.DirectoryPath);
            _messageBus.Publish(new AlbumUpdatedEvent(albumToRescan));
        });
    }

    private void AddAlbums(params IEnumerable<Audora.Core.Models.Album> albums)
    {
        foreach (var album in albums)
        {
            Albums.Add(album.Id, album);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}