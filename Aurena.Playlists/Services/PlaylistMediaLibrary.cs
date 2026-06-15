// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.Playlists.Repository;
using Aurena.Playlists.SmartPlaylists;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Playlists.Services;

internal sealed class PlaylistMediaLibrary : IHostedService, ISmartPlaylistRefresher
{
    private const int BatchRetrieveCount = 10;
    private readonly BuiltInSmartPlaylists _builtIns;
    private readonly ILogger<PlaylistMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly ISmartPlaylistEngine _smartEngine;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly Dictionary<string, ITrackSource> _trackSources;

    // Cancelled and replaced each time a new load request arrives, so an
    // in-progress load yields immediately when a newer request supersedes it.
    private CancellationTokenSource _loadCts = new();

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        IEnumerable<ITrackSource> trackSources,
        ISmartPlaylistEngine smartEngine,
        BuiltInSmartPlaylists builtIns,
        ILogger<PlaylistMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _smartEngine = smartEngine;
        _builtIns = builtIns;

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

            await AddBuiltInSmartPlaylistsAsync(cts.Token);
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

            // A smart playlist is saved as a query with no stored tracks, so run it now to populate the
            // shared instance before publishing — otherwise the editor list and the main grid show it
            // empty until the next full load.
            await MaterializeIfSmartAsync(e.Playlist);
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

            // Re-run a smart playlist's query so an edited definition refreshes its tracks in place.
            await MaterializeIfSmartAsync(e.Playlist);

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

    // Materialises + resolves a smart playlist (no-op for manual playlists, whose tracks the caller
    // already supplied). Used on add/save so a freshly created or edited smart playlist shows its tracks
    // immediately, without waiting for the next full library load.
    private async Task MaterializeIfSmartAsync(Playlist playlist)
    {
        if (playlist.IsSmart)
        {
            await ResolvePlaylistTracksAsync(playlist);
        }
    }

    // ISmartPlaylistRefresher: re-run a smart playlist's query in place so opening/selecting it reflects
    // the current library. Awaited before the open so playback starts on the fresh set. Manual playlists
    // keep their stored tracks untouched.
    public Task RefreshAsync(Playlist playlist) => MaterializeIfSmartAsync(playlist);

    private async Task ResolvePlaylistTracksAsync(Playlist playlist)
    {
        await MaterializeSmartPlaylistAsync(playlist);

        // Resolve per source in one batched call rather than one round trip per track, so opening or
        // loading a large playlist scales with the number of sources, not the number of tracks. Resolved
        // tracks come back unordered and possibly short (unresolvable ids dropped), so match them back to
        // their PlaylistTracks by id; an unmatched track stays null and surfaces as an UnresolvedTrack.
        foreach (var group in playlist.PlaylistTracks.GroupBy(pt => pt.SourceId))
        {
            if (!_trackSources.TryGetValue(group.Key, out var source))
            {
                continue;
            }

            var pending = group.ToList();
            var resolved = await source.ResolveManyAsync(pending.ConvertAll(pt => pt.TrackId));
            var byId = resolved
                .GroupBy(t => t.Id.ToString())
                .ToDictionary(g => g.Key, g => g.First());

            foreach (var pt in pending)
            {
                pt.ResolvedTrack = byId.GetValueOrDefault(pt.TrackId);
            }
        }
    }

    // A smart playlist stores a query, not tracks: run it now to produce the (SourceId, TrackId) keys as
    // transient PlaylistTracks, which the normal resolve loop then turns into playable tracks. Re-running
    // on each load is what makes a smart playlist track the library. A failed query yields an empty list
    // rather than breaking the load.
    private async Task MaterializeSmartPlaylistAsync(Playlist playlist)
    {
        var definition = SmartPlaylistSerializer.Deserialize(playlist.DefinitionJson);
        if (definition is null)
        {
            return;
        }

        try
        {
            var keys = await _smartEngine.ExecuteAsync(definition);
            playlist.SyncTracks(keys
                .Select(k => new PlaylistTrack(k.SourceId, k.TrackId))
                .ToList());
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to evaluate smart playlist '{Name}'", playlist.Name);
            playlist.SyncTracks([]);
        }
    }

    // The built-in smart playlists are not persisted, so they are evaluated and surfaced on every load
    // alongside the user's playlists.
    private async Task AddBuiltInSmartPlaylistsAsync(CancellationToken cancellationToken)
    {
        var builtIns = _builtIns.CreateAll();
        foreach (var playlist in builtIns)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            await ResolvePlaylistTracksAsync(playlist);
        }

        AddAndPublishPlaylists([.. builtIns]);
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