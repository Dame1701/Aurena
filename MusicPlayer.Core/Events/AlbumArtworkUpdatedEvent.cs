using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record AlbumArtworkUpdatedEvent(Album Album) : AppEvent;