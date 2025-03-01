using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record AlbumChangedEvent(Album? NewAlbum) : AppEvent;