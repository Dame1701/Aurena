using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record TrackChangedEvent(Track? NewTrack) : AppEvent;