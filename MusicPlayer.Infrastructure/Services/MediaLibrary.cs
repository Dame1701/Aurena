using Avalonia.Threading;
using MusicPlayer.Core;
using MusicPlayer.Core.AppEventDispatchers;
using MusicPlayer.Core.AppEventHandlers;
using MusicPlayer.Core.AppEvents;
using MusicPlayer.Core.EventArgs;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Repositories;
using MusicPlayer.Core.Services;
using MusicPlayer.Infrastructure.Extensions;

namespace MusicPlayer.Infrastructure.Services;

public class MediaLibrary(Dispatcher dispatcher, IAlbumRepository albumRepository, ISearchService searchService)
    : IMediaLibrary
{
    private const int BatchRetrieveCount = 10;

    private bool _stopRequested;
    private ScannerState _state = ScannerState.Idle;
    private readonly Dictionary<string, string> _artworkPaths = [];

    private readonly AlbumsAddedUpdatedAppEventDispatcher _albumsAddedUpdatedAppEventDispatcher = new();

    public List<Album> Albums { get; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    public ScannerState State
    {
        get => _state;
        set
        {
            _state = value;
            RaiseStateChanged(_state);
        }
    }

    public List<string> Errors { get; } = [];

    public event EventHandler<ScannerCompletedEventArgs>? Completed;

    public event EventHandler<ScannerInfoEventArgs>? Info;

    public event EventHandler<ScannerStateChangedEventArgs>? StateChanged;

    public void RegisterEventHandler(IAppEventHandler<AlbumsAddedUpdatedEvent> handler)
    {
        _albumsAddedUpdatedAppEventDispatcher.RegisterEventHandler(handler);
    }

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
            _albumsAddedUpdatedAppEventDispatcher.Publish(new AlbumsAddedUpdatedEvent(Albums, true));
            return;
        }

        var albumIds = searchService.SearchAlbums(searchTerms);
        if (albumIds.Count > 0)
        {
            _albumsAddedUpdatedAppEventDispatcher
                .Publish(new AlbumsAddedUpdatedEvent(Albums.Where(a => albumIds.Contains(a.Id)).ToList(), true));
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

            State = ScannerState.RetrievingArtwork;
            await RetrieveArtwork();

            State = ScannerState.Idle;
            RaiseCompleted([], Errors);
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
        // This will retrieve any artwork we don't have from ITunes eventually
        await foreach (var album in albumRepository.GetAllAlbumsAsyncEnumerable())
        {
            if (_artworkPaths.TryGetValue(album.DirectoryPath, out var path))
            {
                album.ArtworkPath = path;
                await albumRepository.AddOrUpdateAlbumAsync(album);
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
                _artworkPaths.Add(fileInfo.Directory.FullName, fileInfo.FullName);
            }

            return;
        }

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

        RaiseInfoChanged($"Processed: {track.Name} in album: {album.Name}, path: {filePath}");
    }

    private void RaiseStateChanged(ScannerState state)
    {
        dispatcher.Invoke(() => StateChanged?.Invoke(this, new ScannerStateChangedEventArgs(state)));
    }

    private void RaiseInfoChanged(string info)
    {
        dispatcher.Invoke(() => Info?.Invoke(this, new ScannerInfoEventArgs(info)));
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

        _albumsAddedUpdatedAppEventDispatcher.Publish(new AlbumsAddedUpdatedEvent(albums, true));
    }

    private void RaiseCompleted(List<Album> albums, List<string> errors)
    {
        dispatcher.Invoke(() => Completed?.Invoke(this, new ScannerCompletedEventArgs(albums, errors)));
    }

    /*
    public async Task GetArtwork()
    {
        Task.Run(async () =>
        {
            var file = TagLib.File.Create(_playerEngine.MediaPath);


            // If file contains artwork in tags this will extract it
            // var bin = file.Tag.Pictures[0].Data.Data;
            // File.WriteAllBytes("album_artwork.jpg", bin);


            await GetArtworkFromITunes(file.Tag.Album, file.Tag.GetLikelyArtist());
        });
    }
    */


    private async Task GetArtworkFromITunes(string album, string artist)
    {
        var url =
            $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artist + " " + album)}&entity=album&limit=1";

        using var client = new HttpClient();
        var response = await client.GetStringAsync(url);

        if (response.Contains("artworkUrl100"))
        {
            var artworkUrl = response.Split(["\"artworkUrl100\":\""], StringSplitOptions.None)[1]
                .Split('\"')[0]
                .Replace("100x100", "600x600"); // Get higher resolution

            var imageData = await client.GetByteArrayAsync(artworkUrl);
            //await File.WriteAllBytesAsync("album_artwork.jpg", imageData);
            //Console.WriteLine("Downloaded album artwork.");
        }
        else
        {
            //Console.WriteLine("Artwork not found.");
        }
    }
}