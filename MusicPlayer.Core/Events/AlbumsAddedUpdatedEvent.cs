using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record AlbumsAddedUpdatedEvent(List<Album> Albums, bool Added) : AppEvent;