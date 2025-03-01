using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record TrackPositionChangedEvent(Track Track, float Position) : AppEvent;