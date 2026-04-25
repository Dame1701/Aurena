// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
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

    // Cancelled and replaced each time a new load request arrives, so an
    // in-progress load yields immediately when a newer request supersedes it.
    private CancellationTokenSource _loadCts = new();

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ILogger<PlaylistMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync).BindToApplicationLifetime();
        _messageBus.Subscribe<AddPlaylistEvent>(AddPlaylist).BindToApplicationLifetime();
        _messageBus.Subscribe<PlaylistUpdatedEvent>(PlaylistUpdated).BindToApplicationLifetime();
        _messageBus.Subscribe<RemovePlaylistEvent>(RemovePlaylist).BindToApplicationLifetime();
        _messageBus.Subscribe<TracksRemovedEvent>(OnTracksRemoved).BindToApplicationLifetime();
    }

    public MediaLibraryId Id => MediaLibraryIds.PlaylistMediaLibraryId;

    private ConcurrentDictionary<PlaylistId, Models.Playlist> Playlists { get; } = new();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        await context.Database.MigrateAsync(cancellationToken);

        // Remove any playlist tracks whose source track no longer exists in the album store.
        // This reconciles orphans that accumulated before event-driven cleanup was in place.
        var deletedCount = await context.Database.ExecuteSqlRawAsync(
            "DELETE FROM Pls_PlaylistTrack WHERE TrackId NOT IN (SELECT Id FROM Alb_AlbumTrack)",
            cancellationToken);

        if (deletedCount > 0)
        {
            _logger.LogWarning("Removed {Count} orphaned playlist tracks on startup", deletedCount);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _loadCts.Cancel();
        return Task.CompletedTask;
    }

    public Models.Playlist GetPlaylist(PlaylistId id)
    {
        return Playlists[id];
    }

    public IEnumerable<Models.Playlist> SearchPlaylists(string query)
    {
        return Playlists.Values
            .Where(p => p.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private async Task RequestItemsAsync(MediaLibraryRequestItemsEvent e)
    {
        if (e.Id != Id)
        {
            return;
        }

        // Cancel any in-progress load and start fresh.
        var cts = new CancellationTokenSource();
        var oldCts = Interlocked.Exchange(ref _loadCts, cts);
        oldCts.Cancel();
        oldCts.Dispose();

        using var scope = _serviceScopeFactory.CreateScope();
        var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var counter = 0;
        var retrievedBatch = new List<Models.Playlist>();

        try
        {
            await foreach (var playlist in playlistRepository.GetAllPlaylistsAsyncEnumerable()
                               .WithCancellation(cts.Token))
            {
                if (cts.Token.IsCancellationRequested)
                {
                    return;
                }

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
        catch (OperationCanceledException)
        {
            // Superseded by a newer request — discard silently.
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
                Playlists.TryAdd(e.Playlist.Id, e.Playlist);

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
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

                var existingPlaylist = await playlistRepository.GetPlaylistByIdAsync(e.Playlist.Id);

                await playlistRepository.AddOrUpdateAsync(e.Playlist);

                if (existingPlaylist is not null)
                {
                    Playlists[existingPlaylist.Id] = e.Playlist;
                    // Do not re-publish PlaylistUpdatedEvent — the UI view models already received
                    // the original event that triggered this save. Re-publishing would cause an
                    // infinite loop since this handler subscribes to the same event type.
                }
                else
                {
                    Playlists.TryAdd(e.Playlist.Id, e.Playlist);
                    _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to update playlist '{Name}'", e.Playlist.Name);
            }
        });
    }

    private void RemovePlaylist(RemovePlaylistEvent e)
    {
        Task.Run(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

                await playlistRepository.DeletePlaylistAsync(e.Id);
                Playlists.TryRemove(e.Id, out _);
                _messageBus.Publish(new PlaylistRemovedEvent(e.Id));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to remove playlist '{Id}'", e.Id);
            }
        });
    }

    private void OnTracksRemoved(TracksRemovedEvent e)
    {
        Task.Run(async () =>
        {
            try
            {
                using var scope = _serviceScopeFactory.CreateScope();
                var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

                var affectedIds = await playlistRepository.RemoveTracksFromAllPlaylistsAsync(e.TrackIds);

                foreach (var playlistId in affectedIds)
                {
                    var updated = await playlistRepository.GetPlaylistByIdAsync(playlistId);
                    if (updated is not null)
                    {
                        Playlists[playlistId] = updated;
                        _messageBus.Publish(new PlaylistUpdatedEvent(updated));
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to remove orphaned tracks from playlists");
            }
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