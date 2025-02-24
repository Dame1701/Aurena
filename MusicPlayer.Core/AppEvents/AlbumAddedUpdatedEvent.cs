using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.AppEvents;

public record AlbumAddedUpdatedEvent(Album Album) : ApplicationEvent;