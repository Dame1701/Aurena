using MusicPlayer.Core.Models;
using ReactiveUI;

namespace MusicPlayer.ViewModels;

public class TrackViewModel(Track track) : ReactiveObject
{
    public Track Track { get; } = track;
}