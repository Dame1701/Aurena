using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class TrackViewModel(Track track) : ViewModelBase
{
    public Track Track { get; } = track;
}