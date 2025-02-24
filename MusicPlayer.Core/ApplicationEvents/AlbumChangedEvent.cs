using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.ApplicationEvents;

public record AlbumChangedEvent(Album? NewAlbum) : ApplicationEvent;