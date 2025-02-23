using MusicPlayer.Core.Models;

namespace MusicPlayer.Core.DomainEvents;

public record AlbumChangedEvent(Album? NewAlbum) : DomainEvent;