using MusicPlayer.Core.Models;

namespace MusicPlayer.ViewModels;

public class TrackViewModel(Track track)
{
    public Track Track { get; } = track;
}