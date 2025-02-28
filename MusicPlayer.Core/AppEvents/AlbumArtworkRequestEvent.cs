using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.AppEvents;

public record AlbumArtworkRequestEvent(Album Album) : ApplicationEvent;