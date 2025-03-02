using MusicPlayer.Core.Events;
using MusicPlayer.Models;

namespace MusicPlayer.Events;

public record AlbumViewChangedEvent(AlbumTrackListView NewTrackListView) : AppEvent;