using MusicPlayer.Core;
using MusicPlayer.Core.EventArgs;
using MusicPlayer.Core.Models;
using MusicPlayer.Infrastructure.Extensions;

namespace MusicPlayer.Infrastructure.Services;

public class MediaScanner : IMediaScanner
{
    private bool _stopRequested;

    private Dictionary<string, Album> Albums { get; } = [];

    public string DirectoryPath { get; set; } = string.Empty;

    private ScannerState _state = ScannerState.Idle;

    public ScannerState State
    {
        get => _state;
        set
        {
            _state = value;
            StateChanged?.Invoke(this, new ScannerStateChangedEventArgs(_state));
        }
    }

    public List<string> Errors { get; } = [];

    public event EventHandler? Completed;

    public event EventHandler? Info;

    public event EventHandler? StateChanged;


    public void Scan()
    {
        _stopRequested = false;
        Errors.Clear();

        if (!Directory.Exists(DirectoryPath))
        {
            Errors.Add($"Could not find {DirectoryPath}");
            return;
        }

        State = ScannerState.Scanning;
        Task.Run(() =>
        {
            ScanDirectory(DirectoryPath);
            State = ScannerState.Idle;
            Completed?.Invoke(this, new ScannerCompletedEventArgs(Errors));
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

    private void ScanDirectory(string path)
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
                ProcessFile(filePath);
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
                ScanDirectory(directoryPath);
            }
            catch (Exception ex)
            {
                Errors.Add($"Error accessing directory '{directoryPath}': {ex.Message}");
            }
        }
    }

    private void ProcessFile(string filePath)
    {
        string albumName;
        var artistName = "Unknown";
        var directoryInfo = new DirectoryInfo(filePath);

        var track = new Track(filePath);

        var mediaFileMetadata = TagLib.File.Create(filePath);
        if (mediaFileMetadata is not null)
        {
            albumName = mediaFileMetadata.Tag.Album;
            artistName = mediaFileMetadata.Tag.GetLikelyArtist();
            track.Name = mediaFileMetadata.Tag.Title;
            track.Index = (int)mediaFileMetadata.Tag.Track;
        }
        else
        {
            albumName = directoryInfo.Name;
        }

        if (!Albums.TryGetValue(albumName, out var album))
        {
            if (album is null)
            {
                album = new Album
                {
                    Name = albumName,
                    Artist = artistName,
                    DirectoryPath = directoryInfo.FullName
                };
                Albums.Add(albumName, album);
            }
        }

        album.Tracks.Add(track);

        Info?.Invoke(
            this,
            new ScannerInfoEventArgs($"Processed: {track.Name} in album: {album.Name}, path: {filePath}"));
    }

    private void SetInfo(string info)
    {
        Info?.Invoke(this, EventArgs.Empty);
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