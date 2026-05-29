// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.TypedIds;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

public class AlbumTrackStore : ITrackStore
{
    private readonly Dictionary<Guid, Models.Album> _albums = new();
    private readonly IMediaPoolService _mediaPoolService;

    public AlbumTrackStore(IMemoryMessageBus messageBus, IMediaPoolService mediaPoolService)
    {
        _mediaPoolService = mediaPoolService;
        messageBus.Subscribe<AlbumsAddedEvent>(e =>
        {
            foreach (var album in e.Albums)
            {
                _albums[album.CollectionId] = album;
            }
        }).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumAddedEvent>(e => _albums[e.Album.CollectionId] = e.Album).BindToApplicationLifetime();
        messageBus.Subscribe<AlbumUpdatedEvent>(e => _albums[e.Album.CollectionId] = e.Album)
            .BindToApplicationLifetime();
        messageBus.Subscribe<AlbumRemovedEvent>(e => _albums.Remove((Guid)e.Id)).BindToApplicationLifetime();
    }

    public TrackCollection? GetItem(Guid id)
    {
        return _albums.TryGetValue(id, out var album) ? album : null;
    }

    public string? ResolveTrackFilePath(TrackId trackId)
    {
        foreach (var album in _albums.Values)
        {
            var track = album.Tracks.FirstOrDefault(t => t.Id == trackId);
            if (track is not null)
            {
                return _mediaPoolService.ResolvePath(track);
            }
        }

        return null;
    }
}