using System.Diagnostics;
using System.Windows.Input;
using MusicPlayer.Core;
using MusicPlayer.Core.Repositories;
using ReactiveUI;
using TagLib.Asf;
using Guid = System.Guid;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IAlbumRepository _albumRepository;
    private readonly IMediaScanner _mediaScanner;
    private readonly IMediaPlayerEngine _playerEngine;
    
    public ICommand PlayPauseCommand { get; }
    
    public ICommand SkipPreviousCommand { get; }
    
    public ICommand SkipNextCommand { get; }
    
    public PlayerTransportViewModel(
        IAlbumRepository albumRepository,
        IMediaScanner mediaScanner,
        IMediaPlayerEngine playerEngine)
    {
        _albumRepository = albumRepository;
        _mediaScanner = mediaScanner;
        _playerEngine = playerEngine;

        _playerEngine.Load("/home/damien/Music/London Grammar/Truth Is A Beautiful Thing/01 Rooting For You.m4a");

        _playerEngine.StateChanged += (sender, args) => { OnPropertyChanged(nameof(State)); };
        _playerEngine.PositionChanged += (sender, args) => { OnPropertyChanged(nameof(Position)); };

        _mediaScanner.Completed += (sender, args) =>
        {
            Debug.WriteLine("Completed");
        };

        _mediaScanner.StateChanged += (sender, args) =>
        {
            Debug.WriteLine($"StateChanged: {args.State}");
        };

        _mediaScanner.Info += (sender, args) =>
        {
            Debug.WriteLine(args.Info);
        };
        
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
        //var album = _albumRepository.GetAlbumById(new Guid("06490480-8A89-4C01-B44F-351141B5DCD0"));
        _mediaScanner.DirectoryPath = "/media/damien/The Beast/Users/Damien/Music/Albums/";
        _mediaScanner.Scan();
    }

    private void SkipNext()
    {
        _mediaScanner.Stop();
    }
}