// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Repositories;
using Audora.Core.Services;
using Audora.Core.TypedIds;

namespace Audora.Infrastructure.Services;

internal sealed class PlaylistMediaLibrary : IPlaylistMediaLibrary
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IPlaylistRepository _playlistRepository;

    private const int BatchRetrieveCount = 10;
    
    public List<Playlist> Playlists { get; } = [];

    public PlaylistMediaLibrary(IMemoryMessageBus messageBus,
        IPlaylistRepository playlistRepository,
        ISearchService searchService)
    {
        _messageBus = messageBus;
        _playlistRepository = playlistRepository;

        _messageBus.Subscribe<AddPlaylistEvent>(AddPlaylist);
        _messageBus.Subscribe<UpdatePlaylistEvent>(UpdatePlaylist);
        _messageBus.Subscribe<RemovePlaylistEvent>(RemovePlaylist);
    }

    public Playlist? GetPlaylist(PlaylistId id)
    {
        return Playlists.SingleOrDefault(x => x.Id == id);
    }

    public void GetPlaylistsFromDb()
    {
        Task.Run(async () =>
        {
            var counter = 0;
            var retrievedBatch = new List<Playlist>();

            try
            {
                await foreach (var playlist in _playlistRepository.GetAllPlaylistsAsyncEnumerable())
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
            await _playlistRepository.AddOrUpdateAsync(e.Playlist);
            Playlists.Add(e.Playlist);

            _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
        });
    }

    private void UpdatePlaylist(UpdatePlaylistEvent e)
    {
        Task.Run(async () =>
        {
            var existingPlaylist = await _playlistRepository.GetPlaylistByIdAsync(e.Playlist.Id);
            if (existingPlaylist is null)
            {
                await _playlistRepository.AddOrUpdateAsync(e.Playlist);
                Playlists.Add(e.Playlist);

                _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
            }
        });
    }

    private void RemovePlaylist(RemovePlaylistEvent e)
    {
        Task.Run(async () =>
        {
            var existingPlaylist = Playlists.SingleOrDefault(x => x.Id == e.Id);
            if (existingPlaylist is not null)
            {
                await _playlistRepository.DeletePlaylistAsync(e.Id);
                Playlists.Remove(existingPlaylist);
                
                _messageBus.Publish(new PlaylistRemovedEvent(e.Id));
            }
        });
    }
    
    private void AddAndPublishPlaylists(params List<Playlist> playlists)
    {
        foreach (var playlist in Playlists.ToList())
        {
            if (!Playlists.Contains(playlist))
            {
                Playlists.Add(playlist);
            }
        }

        _messageBus.Publish(new PlaylistsAddedEvent(playlists));
    }
}