using System.Text.Json;
using MusicPlayer.Core;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Core.Services;
using MusicPlayer.Infrastructure.Extensions;

namespace MusicPlayer.Infrastructure.Services;

public class MediaLibrary(
    HttpClient httpClient,
    JsonSerializerOptions jsonSerializerOptions,
    IMemoryMessageBus messageBus, 
    IAlbumRepository albumRepository, 
    ISearchService searchService) : IMediaLibrary
{
    private const int BatchRetrieveCount = 10;

    private bool _stopRequested;
    private readonly Dictionary<string, string> _artworkPaths = [];
    
    public List<Album> Albums { get; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    public ScannerState State { get; set; } = ScannerState.Idle;

    public List<string> Errors { get; } = [];

    public void GetAlbumsFromDb()
    {
        Task.Run(async () =>
        {
            State = ScannerState.LoadingAlbumsFromDb;

            var counter = 0;
            var retrievedBatch = new List<Album>();

            await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
            {
                if (counter > 0 && counter % BatchRetrieveCount == 0)
                {
                    AddAndPublishAlbums(retrievedBatch);
                    searchService.AddAlbumsToSearchIndex(retrievedBatch);

                    counter = 0;
                    retrievedBatch.Clear();
                }

                retrievedBatch.Add(album);
                counter++;
            }

            if (retrievedBatch.Count > 0)
            {
                AddAndPublishAlbums(retrievedBatch);
                searchService.AddAlbumsToSearchIndex(retrievedBatch);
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
            messageBus.Publish(new AlbumsAddedUpdatedEvent(Albums, true));
            return;
        }

        var albumIds = searchService.SearchAlbums(searchTerms);
        if (albumIds.Count > 0)
        {
            messageBus.Publish(new AlbumsAddedUpdatedEvent(
                Albums.Where(a => albumIds.Contains(a.Id)).ToList(), true));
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
            messageBus.Publish(new MediaFileScannedEvent(null));

            State = ScannerState.RetrievingArtwork;
            await RetrieveArtwork();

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

    private async Task RetrieveArtwork()
    {
        httpClient.DefaultRequestHeaders.Add("User-Agent", "MusicFlipper/1.0");
        
        // This will retrieve any artwork we don't have from ITunes eventually
        await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
        {
            if (_artworkPaths.TryGetValue(album.DirectoryPath, out var path))
            {
                album.ArtworkPath = path;
                await albumRepository.AddOrUpdateAlbumAsync(album);
            }
            else
            {
                // This is a hack - make a proper event or have a general info event
                messageBus.Publish(new MediaFileScannedEvent($"Getting artwork for: {album.Artist}, {album.Name}"));
                
                var artworkPath = FileTypes.CreateArtworkFilename(album.DirectoryPath);
                if (await GetArtworkFromITunes(album.Name.Trim(), album.Artist.Trim(), artworkPath))
                {
                    album.ArtworkPath = path;
                    await albumRepository.AddOrUpdateAlbumAsync(album);
                }
            }
        }

        messageBus.Publish(new MediaFileScannedEvent(null));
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
                _artworkPaths.Add(fileInfo.Directory.FullName, fileInfo.FullName);
            }

            return;
        }

        messageBus.Publish(new MediaFileScannedEvent(filePath));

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

        var album = await albumRepository.FindAlbumByNameAsync(albumName);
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

        await albumRepository.AddOrUpdateAlbumAsync(album);

        if (added)
        {
            AddAndPublishAlbums(album);
            searchService.AddAlbumsToSearchIndex(album);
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
        
        messageBus.Publish(new AlbumsAddedUpdatedEvent(albums, true));
    }
    
    private async Task<bool> GetArtworkFromITunes(string album, string artist, string outputFilename)
    {
        var response = await httpClient.GetAsync(ArtworkUrls.GetItunesUrl(album, 10));
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine("Error fetching data.");
            return false;
        }
        
        var jsonResponse = await response.Content.ReadAsStringAsync();
        var searchResponse = JsonSerializer.Deserialize<AppleITunesSearchResponseDto>(jsonResponse, jsonSerializerOptions);

        var foundArtwork = searchResponse?.Results.FirstOrDefault(a => a.ArtistName == artist);
        if (foundArtwork is null)
        {
            return false;
        }

        var imageData = await httpClient.GetByteArrayAsync(foundArtwork.ArtworkUrl600);
        await File.WriteAllBytesAsync(outputFilename, imageData);
            
        Thread.Sleep(5000);
        return true;
    }
}