// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using MusicPlayer.Core;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Core.Services;

namespace MusicPlayer.Infrastructure.Services;

internal sealed class ArtworkService : IArtworkService
{
    private readonly Dictionary<string, string> _artworkPaths = [];
    
    private readonly HttpClient _httpClient;
    private readonly JsonSerializerOptions _jsonSerializerOptions;
    
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAlbumRepository _albumRepository;
    
    public ArtworkService(HttpClient httpClient,
        JsonSerializerOptions jsonSerializerOptions,
        IAlbumRepository albumRepository,
        IMemoryMessageBus messageBus)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "MusicFlipper/1.0");
        
        _jsonSerializerOptions = jsonSerializerOptions;
        
        _messageBus = messageBus;
        _messageBus.Subscribe<AlbumArtworkRequestEvent>(AlbumArtworkRequest);
        
        _albumRepository = albumRepository;
    }
    
    public void AddArtworkPath(string albumDirectory, string albumArtworkPath)
    {
        _artworkPaths.Add(albumDirectory, albumArtworkPath);
    }
    
    public async Task RetrieveAllArtwork()
    {
        // This will retrieve any artwork we don't have from ITunes eventually
        await foreach (var album in _albumRepository.GetAllAlbumsAsyncEnumerable())
        {
            if (_artworkPaths.TryGetValue(album.DirectoryPath, out var path))
            {
                album.ArtworkPath = path;
                await _albumRepository.AddOrUpdateAlbumAsync(album);
            }
            else
            {
                // This is a hack - make a proper event or have a general info event
                _messageBus.Publish(new MediaFileScannedEvent($"Getting artwork for: {album.Artist}, {album.Name}"));
                
                if (await GetArtwork(album))
                {
                    album.ArtworkPath = path;
                    await _albumRepository.AddOrUpdateAlbumAsync(album);
                    
                    _messageBus.Publish(new AlbumArtworkUpdatedEvent(album.Id));
                }
            }
        }

        _messageBus.Publish(new MediaFileScannedEvent(null));
    }
    
    public async Task<bool> GetArtwork(Album album)
    {
        return await GetArtworkFromITunes(album.Name, album.Artist, album.GenerateArtworkPath());
    }

    private void AlbumArtworkRequest(AlbumArtworkRequestEvent e)
    {
        var path = e.Album.GenerateArtworkPath();
        
        Task.Run(async () =>
        {
            var result = await GetArtworkFromITunes(
                e.Album.Name, 
                e.Album.Artist, 
                e.Album.GenerateArtworkPath());

            if (result)
            {
                e.Album.ArtworkPath = path;
                await _albumRepository.AddOrUpdateAlbumAsync(e.Album);
                
                _messageBus.Publish(new AlbumArtworkUpdatedEvent(e.Album.Id));
            }
        });
    }
    
    private async Task<bool> GetArtworkFromITunes(string albumName, string artist, string outputFilename)
    {
        albumName = albumName.SanatiseName();
        var response = await _httpClient.GetAsync(ArtworkUrls.GetItunesUrl(albumName, 10));
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine("Error fetching data.");
            return false;
        }
        
        var jsonResponse = await response.Content.ReadAsStringAsync();
        var searchResponse = JsonSerializer.Deserialize<AppleITunesSearchResponseDto>(jsonResponse, _jsonSerializerOptions);

        var foundArtwork = searchResponse?.Results.FirstOrDefault(a => a.ArtistName == artist);
        if (foundArtwork is null)
        {
            return false;
        }

        var imageData = await _httpClient.GetByteArrayAsync(foundArtwork.ArtworkUrl600);
        await File.WriteAllBytesAsync(outputFilename, imageData);
            
        Thread.Sleep(500);
        return true;
    }
}