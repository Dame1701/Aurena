// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.TypedIds;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Playlist.Plugin.Events;
using Playlist.Plugin.Repository;

namespace Playlist.Plugin.Services;

internal sealed class PlaylistMediaLibrary : IHostedService
{
    private const int BatchRetrieveCount = 10;
    private readonly ILogger<PlaylistMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ILogger<PlaylistMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.Subscribe<AddPlaylistEvent>(AddPlaylist);
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated);
        _messageBus.Subscribe<RemovePlaylistEvent>(RemovePlaylist);
    }

    public MediaLibraryId Id => MediaLibraryIds.PlaylistMediaLibraryId;

    private Dictionary<PlaylistId, Models.Playlist> Playlists { get; } = [];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Models.Playlist GetPlaylist(PlaylistId id)
    {
        return Playlists[id];
    }

    // TODO if multiple calls are made, cancel the previous and start again.
    // Might be able to do this with RX.....
    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        using var scope = _serviceScopeFactory.CreateScope();
        var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var counter = 0;
        var retrievedBatch = new List<Models.Playlist>();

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
            _logger.LogError(ex, "Failed to load playlists from database");
        }
    }

    private void AddPlaylist(AddPlaylistEvent e)
    {
        Task.Run(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

                await playlistRepository.AddOrUpdateAsync(e.Playlist);
                Playlists.Add(e.Playlist.Id, e.Playlist);

                _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to add playlist '{Name}'", e.Playlist.Name);
            }
        });
    }

    private void PlaylistUpdated(PlaylistUpdatedEvent e)
    {
        Task.Run(async () =>
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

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
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

            await playlistRepository.DeletePlaylistAsync(e.Id);
            Playlists.Remove(e.Id);
            _messageBus.Publish(new PlaylistRemovedEvent(e.Id));
        });
    }

    private void AddAndPublishPlaylists(params List<Models.Playlist> playlists)
    {
        foreach (var playlist in playlists)
        {
            Playlists.TryAdd(playlist.Id, playlist);
        }

        _messageBus.Publish(new PlaylistsAddedEvent(playlists));
    }
}