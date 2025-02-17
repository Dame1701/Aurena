using System.Windows.Input;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class PlayerTransportViewModel : ViewModelBase
{
    private readonly IMediaPlayerEngine _playerEngine;
    
    public ICommand PlayCommand { get; }
    
    public ICommand PauseCommand { get; }
    
    public PlayerTransportViewModel(IMediaPlayerEngine playerEngine)
    {
        _playerEngine = playerEngine;
        
        _playerEngine.Load("/home/damien/Music/London Grammar/Truth Is A Beautiful Thing/01 Rooting For You.m4a");
        _playerEngine.PositionChanged += (sender, args) =>
        {
            OnPropertyChanged(nameof(Position));
        };
        
        PlayCommand = ReactiveCommand.Create(() =>
        {
            _playerEngine.Play();
        });
        
        PauseCommand = ReactiveCommand.Create(() =>
        {
            _playerEngine.Pause();
        });
    }
    
    public float Position
    {
        get => _playerEngine.CurrentPosition;
        set => _playerEngine.CurrentPosition = value;
    }
    
    public string Test { get; } = "Welcome to Avalonia!";
}