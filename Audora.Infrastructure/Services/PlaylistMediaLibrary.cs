// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Infrastructure.Services;

internal sealed class PlaylistMediaLibrary : IPlaylistMediaLibrary
{
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly IMemoryMessageBus _messageBus;
    private const int BatchRetrieveCount = 10;

    public MediaLibraryId Id => MediaLibraryIds.PlaylistMediaLibraryId;
    
    private Dictionary<PlaylistId, Playlist> Playlists { get; } = [];

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus)
    {
        _serviceScopeFactory = serviceScopeFactory;
        
        _messageBus = messageBus;
        _messageBus.Subscribe<MediaLibraryRequestItemsEvent>(RequestItems);
        _messageBus.Subscribe<AddPlaylistEvent>(AddPlaylist);
        _messageBus.Subscribe<UpdatePlaylistEvent>(UpdatePlaylist);
        _messageBus.Subscribe<RemovePlaylistEvent>(RemovePlaylist);
    }

    public Playlist GetPlaylist(PlaylistId id)
    {
        return Playlists[id];
    }

    // TODO if multiple calls are made, cancel the previous and start again.
    // Might be able to do this with RX.....
    private void RequestItems(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }
        
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<IPlaylistRepository>();
            
            var counter = 0;
            var retrievedBatch = new List<Playlist>();

            try
            {
                await foreach (var playlist in playlistRepository.GetAllPlaylistsAsyncEnumerable())
                {
                    if (counter > 0 && counter % BatchRetrieveCount == 0)
                    {
                        AddAndPublishPlaylists(retrievedBatch);

                        counter = 0;
                        retrievedBatch = [];
                    }

                    retrievedBatch.Add(playlist);
                    counter++;
                }

                if (retrievedBatch.Count > 0)
                {
                    AddAndPublishPlaylists(retrievedBatch);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
            }
        });
    }
    
    private void AddPlaylist(AddPlaylistEvent e)
    {
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<IPlaylistRepository>();
            
            await playlistRepository.AddOrUpdateAsync(e.Playlist);
            Playlists.Add(e.Playlist.Id, e.Playlist);

            _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
        });
    }

    private void UpdatePlaylist(UpdatePlaylistEvent e)
    {
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<IPlaylistRepository>();
            
            var existingPlaylist = await playlistRepository.GetPlaylistByIdAsync(e.Playlist.Id);

            await playlistRepository.AddOrUpdateAsync(e.Playlist);

            if (existingPlaylist is not null)
            {
                Playlists[existingPlaylist.Id] = e.Playlist;
                _messageBus.Publish(new PlaylistUpdatedEvent(e.Playlist));
            }
            else
            {
                Playlists.Add(e.Playlist.Id, e.Playlist);
                _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
            }
        });
    }

    private void RemovePlaylist(RemovePlaylistEvent e)
    {
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<IPlaylistRepository>();

            await playlistRepository.DeletePlaylistAsync(e.Id);
            Playlists.Remove(e.Id);
            _messageBus.Publish(new PlaylistRemovedEvent(e.Id));
        });
    }

    private void AddAndPublishPlaylists(params List<Playlist> playlists)
    {
        foreach (var playlist in playlists)
        {
            Playlists.TryAdd(playlist.Id, playlist);
        }

        _messageBus.Publish(new PlaylistsAddedEvent(playlists));
    }
}