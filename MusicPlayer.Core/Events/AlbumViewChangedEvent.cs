using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record AlbumViewChangedEvent(AlbumView NewView) : AppEvent;