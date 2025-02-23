using MusicPlayer.Core.Models;

namespace DomainEventImplementation.DomainEvents;

public record AlbumChangedEvent(Album? NewAlbum) : DomainEvent;