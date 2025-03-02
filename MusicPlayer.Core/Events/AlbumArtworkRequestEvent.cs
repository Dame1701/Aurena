using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record AlbumArtworkRequestEvent(Album Album) : AppEvent;