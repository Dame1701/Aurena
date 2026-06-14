// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.Playlists.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Playlists.Services;

internal sealed class PlaylistMediaLibrary : IHostedService
{
    private const int BatchRetrieveCount = 10;
    private readonly ILogger<PlaylistMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly Dictionary<string, ITrackSource> _trackSources;

    // Cancelled and replaced each time a new load request arrives, so an
    // in-progress load yields immediately when a newer request supersedes it.
    private CancellationTokenSource _loadCts = new();

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IEnumerable<ITrackSource> trackSources,
        ILogger<PlaylistMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<AddPlaylistEvent>(AddPlaylistAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<SavePlaylistEvent>(SavePlaylistAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<RemovePlaylistEvent>(RemovePlaylistAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<TracksRemovedEvent>(OnTracksRemovedAsync).BindToApplicationLifetime();
        _messageBus.SubscribeAsync<PlaylistChangedExternallyEvent>(OnPlaylistChangedExternallyAsync)
            .BindToApplicationLifetime();
    }

    public MediaLibraryId Id => MediaLibraryIds.PlaylistMediaLibraryId;

    private ConcurrentDictionary<PlaylistId, Playlist> Playlists { get; } = new();

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        await PlaylistMigrationsHistory.RenameLegacyTableAsync(context, cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _loadCts.Cancel();
        return Task.CompletedTask;
    }

    public Playlist GetPlaylist(PlaylistId id)
    {
        return Playlists[id];
    }

    public IEnumerable<Playlist> SearchPlaylists(string query)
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

        var cts = new CancellationTokenSource();
        var oldCts = Interlocked.Exchange(ref _loadCts, cts);
        oldCts.Cancel();
        oldCts.Dispose();

        using var scope = _serviceScopeFactory.CreateScope();
        var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var counter = 0;
        var retrievedBatch = new List<Playlist>();

        try
        {
            await foreach (var playlist in playlistRepository.GetAllPlaylistsAsyncEnumerable()
                               .WithCancellation(cts.Token))
            {
                if (cts.Token.IsCancellationRequested)
                {
                    return;
                }

                await ResolvePlaylistTracksAsync(playlist);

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

    // These handlers are registered via SubscribeAsync, so the message bus runs them on this
    // subscriber's serial FIFO queue: one completes before the next starts, in publish order.
    // That ordering is the concurrency guard — it stops two mutations of the same playlist from
    // racing (e.g. a read-modify-write in SavePlaylistAsync overwriting a concurrent edit), so
    // these must stay awaitable and must not offload their work onto Task.Run.
    private async Task AddPlaylistAsync(AddPlaylistEvent e)
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

            await playlistRepository.AddOrUpdateAsync(e.Playlist);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
            Playlists.TryAdd(e.Playlist.Id, e.Playlist);

            _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add playlist '{Name}'", e.Playlist.Name);
        }
    }

    private async Task SavePlaylistAsync(SavePlaylistEvent e)
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

            var existingPlaylist = await playlistRepository.GetPlaylistByIdAsync(e.Playlist.Id);

            await playlistRepository.AddOrUpdateAsync(e.Playlist);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();

            if (existingPlaylist is not null)
            {
                Playlists[existingPlaylist.Id] = e.Playlist;
                _messageBus.Publish(new PlaylistUpdatedEvent(e.Playlist));
            }
            else
            {
                Playlists.TryAdd(e.Playlist.Id, e.Playlist);
                _messageBus.Publish(new PlaylistAddedEvent(e.Playlist));
            }
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Another writer changed this playlist since this copy was loaded. The store wins: reload
            // the current row and notify so open views reconcile to the saved state and adopt the
            // current version as their snapshot (PlaylistUpdatedEvent is a notification, so this
            // refresh does not loop back into another save).
            _logger.LogWarning(ex, "Concurrent update to playlist '{Name}'; reloading current state",
                e.Playlist.Name);
            await ReloadPlaylistAsync(e.Playlist.Id);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to update playlist '{Name}'", e.Playlist.Name);
        }
    }

    // A writer outside the desktop edit flow (the embedded Subsonic server) committed a change
    // directly, bypassing this cache. Reload the row so the cache and any open views reflect it,
    // which also re-stamps the in-memory copy's concurrency version — turning a change that would
    // otherwise only surface as a conflict on the next desktop save into a silent refresh.
    private Task OnPlaylistChangedExternallyAsync(PlaylistChangedExternallyEvent e)
    {
        return ReloadPlaylistAsync(e.Id);
    }

    private async Task ReloadPlaylistAsync(PlaylistId id)
    {
        using var scope = _serviceScopeFactory.CreateScope();
        var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var current = await playlistRepository.GetPlaylistByIdAsync(id);
        if (current is null)
        {
            if (Playlists.TryRemove(id, out _))
            {
                _messageBus.Publish(new PlaylistRemovedEvent(id));
            }

            return;
        }

        await ResolvePlaylistTracksAsync(current);
        var isNew = !Playlists.ContainsKey(id);
        Playlists[id] = current;

        // A playlist we'd never seen (an external create) has to be announced as an addition so the
        // grid and editor list it; for one already on screen, an update refreshes it in place.
        // PlaylistsAddedEvent (not PlaylistAddedEvent) is used so a create from another client doesn't
        // hijack the desktop's current selection.
        if (isNew)
        {
            _messageBus.Publish(new PlaylistsAddedEvent([current]));
        }
        else
        {
            _messageBus.Publish(new PlaylistUpdatedEvent(current));
        }
    }

    private async Task RemovePlaylistAsync(RemovePlaylistEvent e)
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

            await playlistRepository.DeletePlaylistAsync(e.Id);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
            Playlists.TryRemove(e.Id, out _);
            _messageBus.Publish(new PlaylistRemovedEvent(e.Id));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove playlist '{Id}'", e.Id);
        }
    }

    private async Task OnTracksRemovedAsync(TracksRemovedEvent e)
    {
        try
        {
            using var scope = _serviceScopeFactory.CreateScope();
            var playlistRepository = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

            var affectedIds = await playlistRepository.RemoveTracksFromAllPlaylistsAsync(e.TrackIds);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();

            foreach (var playlistId in affectedIds)
            {
                var updated = await playlistRepository.GetPlaylistByIdAsync(playlistId);
                if (updated is not null)
                {
                    await ResolvePlaylistTracksAsync(updated);
                    Playlists[playlistId] = updated;
                    _messageBus.Publish(new PlaylistUpdatedEvent(updated));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove orphaned tracks from playlists");
        }
    }

    private async Task ResolvePlaylistTracksAsync(Playlist playlist)
    {
        foreach (var pt in playlist.PlaylistTracks)
        {
            if (!_trackSources.TryGetValue(pt.SourceId, out var source))
            {
                continue;
            }

            pt.ResolvedTrack = await source.ResolveAsync(pt.TrackId);
        }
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