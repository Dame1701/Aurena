// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.Infrastructure.Extensions;

namespace Audora.Infrastructure.Services;

internal sealed class MediaLibrary : IMediaLibrary
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumRepository _albumRepository;
    private readonly IPlaylistRepository _playlistRepository;
    private readonly IArtworkService _artworkService;
    private readonly ISearchService _searchService;
    
    private const int BatchRetrieveCount = 10;
    private bool _stopRequested;
    
    public List<Album> Albums { get; } = [];
    
    public List<Playlist> Playlists { get; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    public ScannerState State { get; set; } = ScannerState.Idle;

    public List<string> Errors { get; } = [];

    public MediaLibrary(IMemoryMessageBus messageBus, 
        IAlbumRepository albumRepository,
        IPlaylistRepository playlistRepository,
        IArtworkService artworkService,
        ISearchService searchService)
    {
        _messageBus = messageBus;
        _albumRepository = albumRepository;
        _playlistRepository = playlistRepository;
        _artworkService = artworkService;
        _searchService = searchService;
        
        _messageBus.Subscribe<PlaylistAlbumAddedUpdatedEvent>(PlaylistAlbumAddedUpdated);
        _messageBus.Subscribe<PlaylistAlbumRemovedEvent>(PlaylistAlbumRemoved);
        
        _messageBus.Subscribe<RescanAlbumRequestEvent>(RescanAlbum);
    }

    public Album? GetAlbum(AlbumId albumId)
    {
        return Albums.SingleOrDefault(x => x.Id == albumId);
    }
    
    public void GetAlbumsFromDb()
    {
        Task.Run(async () =>
        {
            State = ScannerState.LoadingAlbumsFromDb;

            var counter = 0;
            var retrievedBatch = new List<Album>();

            await foreach (var album in _albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAndPublishAlbums(retrievedBatch);
                    _searchService.AddAlbumsToSearchIndex(retrievedBatch);

                    counter = 0;
                    retrievedBatch = [];
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAndPublishAlbums(retrievedBatch);
                _searchService.AddAlbumsToSearchIndex(retrievedBatch);
            }

            State = ScannerState.Idle;
        });
    }

    public void SearchAlbums(string searchTerms)
    {
        if (State != ScannerState.Idle)
        {
            return;
        }

        if (string.IsNullOrEmpty(searchTerms))
        {
            _messageBus.Publish(new AlbumsAddedEvent(Albums));
            return;
        }

        var albumIds = _searchService.SearchAlbums(searchTerms);
        if (albumIds.Count > 0)
        {
            _messageBus.Publish(new AlbumsAddedEvent(
                Albums.Where(a => albumIds.Contains(a.Id)).ToList()));
        }
    }

    public void Scan()
    {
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
            await ScanDirectory(DirectoryPath);
            _messageBus.Publish(new MediaEngineFileScannedEvent(null));

            State = ScannerState.RetrievingArtwork;
            await _artworkService.RetrieveAllArtwork();

            State = ScannerState.Idle;
        });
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

    private async Task ScanDirectory(string path)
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
                await ProcessFile(filePath);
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
                await ScanDirectory(directoryPath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
            }
        }
    }
    
    private async Task ProcessFile(string filePath)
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

        if (track.Name is null)
        {
            track.Name = fileInfo.Name.Replace(fileInfo.Extension, string.Empty);
        }

        var added = false;

        var album = await _albumRepository.FindAlbumByNameAsync(albumName);
        if (album is null)
        {
            album = new Album(
                albumName,
                artistName,
                disc,
                year,
                fileInfo.Directory != null ? fileInfo.Directory.FullName : "Unknown");

            added = true;
        }

        album.Disc = disc;
        album.Year = year;

        var existingTrack = album.Tracks.FirstOrDefault(t => t.Name == track.Name);
        if (existingTrack is null)
        {
            album.Tracks.Add(track);
        }

        await _albumRepository.AddOrUpdateAsync(album);

        if (added)
        {
            AddAndPublishAlbums(album);
            _searchService.AddAlbumsToSearchIndex(album);
        }
    }
    
    private void AddAndPublishAlbums(params List<Album> albums)
    {
        foreach (var album in albums)
        {
            if (!Albums.Contains(album))
            {
                Albums.Add(album);
            }
        }
        
        _messageBus.Publish(new AlbumsAddedEvent(albums));
    }

    private void RescanAlbum(RescanAlbumRequestEvent e)
    {
        var albumToRescan = Albums.Single(a => a.Id == e.Id);

        Task.Run(async () =>
        {
            var album = Albums.Single(a => a.Id == e.Id);
            await ScanDirectory(album.DirectoryPath);
            
            _messageBus.Publish(new AlbumUpdatedEvent(albumToRescan));
        });
    }
    
    private void PlaylistAlbumAddedUpdated(PlaylistAlbumAddedUpdatedEvent e)
    {
        /*
        Task.Run(async () =>
        {
            var existingAlbum = await _albumRepository.GetAlbumByIdAsync(e.Playlist.PlaylistAlbumId);

            if (existingAlbum is null)
            {
                var newAlbum = e.Playlist.ConvertToAlbum();
                await _albumRepository.AddOrUpdateAsync(newAlbum);
                _searchService.AddAlbumsToSearchIndex(newAlbum);
                Albums.Add(newAlbum);

                _messageBus.Publish(new AlbumAddedEvent(newAlbum));
            }
            else
            {
                var updatedAlbum = e.Playlist.ConvertToAlbum();
                await _albumRepository.AddOrUpdateAsync(updatedAlbum);

                Albums.Remove(existingAlbum);
                
                Albums.Add(updatedAlbum);

                _messageBus.Publish(new AlbumUpdatedEvent(updatedAlbum));
            }
        });
        */
    }

    private void PlaylistAlbumRemoved(PlaylistAlbumRemovedEvent e)
    {
        /*
        var existingAlbum = Albums.SingleOrDefault(x => x.Id == e.PlaylistAlbumId);
        if (existingAlbum is not null)
        {
            Albums.Remove(existingAlbum);
            _searchService.RemoveAlbumsFromSearchIndex(existingAlbum);
            
            _playlistRepository.AddOrUpdateAsync(existingAlbum);
        }
        
        _messageBus.Publish(new AlbumRemovedEvent(e.PlaylistAlbumId));
        */
    }
}