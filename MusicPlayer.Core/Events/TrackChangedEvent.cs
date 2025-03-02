using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record TrackChangedEvent(Track? NewTrack) : AppEvent;