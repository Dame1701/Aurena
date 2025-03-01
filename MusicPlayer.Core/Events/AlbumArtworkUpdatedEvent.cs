using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record AlbumArtworkUpdatedEvent(Album Album) : AppEvent;