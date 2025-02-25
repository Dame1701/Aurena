using System.Diagnostics;
using System.Windows.Input;
using MusicPlayer.Core;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IMediaLibrary _mediaLibrary;
    private readonly IMediaPlayerEngine _playerEngine;

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public PlayerTransportViewModel(
        IMediaLibrary mediaLibrary,
        IMediaPlayerEngine playerEngine)
    {
        _mediaLibrary = mediaLibrary;
        _playerEngine = playerEngine;
        
        _playerEngine.StateChanged += (_, _) => { OnPropertyChanged(nameof(State)); };
        _playerEngine.PositionChanged += (_, _) => { OnPropertyChanged(nameof(Position)); };

        _mediaLibrary.Completed += (_, _) => { Debug.WriteLine("Completed"); };

        _mediaLibrary.StateChanged += (_, args) => { Debug.WriteLine($"StateChanged: {args.State}"); };

        _mediaLibrary.Info += (_, args) => { Debug.WriteLine(args.Info); };

        PlayPauseCommand = ReactiveCommand.Create(Play);
        SkipPreviousCommand = ReactiveCommand.Create(SkipPrevious);
        SkipNextCommand = ReactiveCommand.Create(SkipNext);
    }

    public PlayerTransportViewModel()
    {
    }

    public PlayerState State => _playerEngine.State;

    public float Position
    {
        get => _playerEngine.Position;
        set => _playerEngine.Position = value;
    }

    public void LoadTrack(Track track)
    {
        _playerEngine.Stop();
        _playerEngine.Load(track.FilePath);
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
        _mediaLibrary.DirectoryPath = "/home/damien/Music";
        _mediaLibrary.Scan();
    }

    private void SkipNext()
    {
        _mediaLibrary.Stop();
    }
}