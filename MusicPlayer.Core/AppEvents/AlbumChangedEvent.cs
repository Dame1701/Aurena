using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.AppEvents;

public record AlbumChangedEvent(Album? NewAlbum) : ApplicationEvent;