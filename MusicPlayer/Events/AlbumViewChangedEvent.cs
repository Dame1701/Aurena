using MusicPlayer.Core.Events;
using MusicPlayer.ViewModels;

namespace MusicPlayer.Events;

public record AlbumViewChangedEvent(AlbumView NewView) : AppEvent;