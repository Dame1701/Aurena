using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.AppEvents;

public record AlbumArtworkUpdatedEvent(Album Album) : ApplicationEvent;