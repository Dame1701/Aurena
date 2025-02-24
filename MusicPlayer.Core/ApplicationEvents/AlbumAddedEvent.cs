using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.ApplicationEvents;

public record AlbumAddedEvent(Album? Album) : ApplicationEvent;