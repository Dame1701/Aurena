using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record TrackPlaybackFinishedEvent(Track Track) : AppEvent;