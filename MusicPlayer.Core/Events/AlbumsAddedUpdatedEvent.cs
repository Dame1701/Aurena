using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record AlbumsAddedUpdatedEvent(List<Album> Albums, bool Added) : AppEvent;