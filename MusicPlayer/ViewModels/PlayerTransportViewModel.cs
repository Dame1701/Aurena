using System;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Input;
using MusicPlayer.Extensions;
using MusicPlayer.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IMediaPlayerEngine _playerEngine;

    public ICommand PlayPauseCommand { get; }
    
    public ICommand SkipPreviousCommand { get; }
    
    public ICommand SkipNextCommand { get; }
    
    public PlayerTransportViewModel(IMediaPlayerEngine playerEngine)
    {
        _playerEngine = playerEngine;

        _playerEngine.Load("/home/damien/Music/London Grammar/Truth Is A Beautiful Thing/01 Rooting For You.m4a");

        _playerEngine.StateChanged += (sender, args) => { OnPropertyChanged(nameof(State)); };
        _playerEngine.PositionChanged += (sender, args) => { OnPropertyChanged(nameof(Position)); };

        PlayPauseCommand = ReactiveCommand.Create(Play);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    private void Play()
    {
        if (State is PlayerState.Stopped or PlayerState.Paused or PlayerState.Idle)
        {
            _playerEngine.Play();
        }
        
        if (State is PlayerState.Playing)
        {
            _playerEngine.Pause();
        }
    }

    private void SkipPrevious()
    {
        
    }

    private void SkipNext()
    {
        if (_playerEngine.MediaPath is not null)
        {
            Task.Run(async () =>
            {
                var file = TagLib.File.Create(_playerEngine.MediaPath);

                /*
                If file contains artwork in tags this will extract it
                var bin = file.Tag.Pictures[0].Data.Data;
                File.WriteAllBytes("album_artwork.jpg", bin);
                */

                await GetArtworkFromITunes(file.Tag.Album, file.Tag.GetLikelyArtist());
            });
        }
    }

    private async Task GetArtworkFromITunes(string album, string artist)
    {
        var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(artist + " " + album)}&entity=album&limit=1";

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