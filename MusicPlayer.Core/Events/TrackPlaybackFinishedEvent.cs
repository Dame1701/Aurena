using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record TrackPlaybackFinishedEvent(Track Track) : AppEvent;