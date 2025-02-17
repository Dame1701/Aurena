using System.Windows.Input;
using MusicPlayer.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IMediaPlayerEngine _playerEngine;

    public ICommand PlayPauseCommand { get; }
    
    public PlayerTransportViewModel(IMediaPlayerEngine playerEngine)
    {
        _playerEngine = playerEngine;

        _playerEngine.Load("/home/damien/Music/London Grammar/Truth Is A Beautiful Thing/01 Rooting For You.m4a");

        _playerEngine.StateChanged += (sender, args) => { OnPropertyChanged(nameof(State)); };
        _playerEngine.PositionChanged += (sender, args) => { OnPropertyChanged(nameof(Position)); };

        PlayPauseCommand = ReactiveCommand.Create(Play);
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
}