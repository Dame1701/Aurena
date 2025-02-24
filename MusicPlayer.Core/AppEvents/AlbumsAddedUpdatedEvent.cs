using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.AppEvents;

public record AlbumsAddedUpdatedEvent(List<Album> Albums, bool Added) : ApplicationEvent;