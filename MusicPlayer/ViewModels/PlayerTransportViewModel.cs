using System.Windows.Input;
using MusicPlayer.Core;
using MusicPlayer.Core.Events;
using MusicPlayer.Core.MessageBus;
using MusicPlayer.Core.Models;
using MusicPlayer.Core.Services;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ReactiveObject
{
    private readonly IMediaPlayerEngine _playerEngine;

    public ICommand PlayPauseCommand { get; }

    public ICommand SkipPreviousCommand { get; }

    public ICommand SkipNextCommand { get; }

    public PlayerTransportViewModel(
        IMemoryMessageBus messageBus,
        IMediaPlayerEngine playerEngine)
    {
        _playerEngine = playerEngine;
        
        messageBus.Subscribe<TrackPositionChangedEvent>(TrackPositionChanged);
        messageBus.Subscribe<MediaPlayerStateChangedEvent>(MediaPlayerStateChanged);
        messageBus.Subscribe<TrackPlaybackFinishedEvent>(TrackFinished);
        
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

    public void LoadTrack(Track track)
    {
        _playerEngine.Load(track);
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
        //_mediaLibrary.DirectoryPath = "/home/damien/Music";
        //_mediaLibrary.Scan();
    }

    private void SkipNext()
    {
        //_mediaLibrary.Stop();
    }

    private void TrackPositionChanged(TrackPositionChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(Position));
    }
    
    private void MediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        this.RaisePropertyChanged(nameof(State));
    }
    
    private void TrackFinished(TrackPlaybackFinishedEvent args)
    {
        Position = 0;
        this.RaisePropertyChanged(nameof(Position));
        //TrackMoveNext(true);
    }
}