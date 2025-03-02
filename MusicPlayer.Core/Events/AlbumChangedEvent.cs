using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.Events;

public sealed record AlbumChangedEvent(Album? NewAlbum) : AppEvent;