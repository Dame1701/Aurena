using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public record AlbumArtworkRequestEvent(Album Album) : AppEvent;