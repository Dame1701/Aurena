using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.ApplicationEvents;

public record AlbumAddedUpdatedEvent(Album Album) : ApplicationEvent;