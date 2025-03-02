using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record TrackPositionChangedEvent(Track Track, float Position) : AppEvent;