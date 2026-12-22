// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using Aurena.Core.Events;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.Events;
using Playlists.Plugin.SmartPlaylists;

namespace Playlists.Plugin.Services;

internal sealed class PlaylistMediaLibrary : IHostedService, ISmartPlaylistRefresher
{
    private const int BatchRetrieveCount = 10;
    private readonly BuiltInSmartPlaylists _builtIns;
    private readonly ILogger<PlaylistMediaLibrary> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _serviceScopeFactory;
    private readonly ISmartPlaylistEngine _smartEngine;

    // Cancelled and replaced each time a new load request arrives, so an
    // in-progress load yields immediately when a newer request supersedes it.
    private CancellationTokenSource _loadCts = new();

    public PlaylistMediaLibrary(
        IServiceScopeFactory serviceScopeFactory,
        IMemoryMessageBus messageBus,
        ISmartPlaylistEngine smartEngine,
        BuiltInSmartPlaylists builtIns,
        ILogger<PlaylistMediaLibrary> logger)
    {
        _logger = logger;
        _serviceScopeFactory = serviceScopeFactory;
        _smartEngine = smartEngine;
        _builtIns = builtIns;

        _messageBus = messageBus;
        _messageBus.SubscribeAsync<MediaLibraryRequestItemsEvent>(RequestItemsAsync);
        _messageBus.SubscribeAsync<AddPlaylistEvent>(AddPlaylistAsync);
        _messageBus.SubscribeAsync<SavePlaylistEvent>(SavePlaylistAsync);
        _messageBus.SubscribeAsync<RemovePlaylistEvent>(RemovePlaylistAsync);
        _messageBus.SubscribeAsync<TracksRemovedEvent>(OnTracksRemovedAsync);
        _messageBus.SubscribeAsync<PlaylistChangedExternallyEvent>(OnPlaylistChangedExternallyAsync);
    }

    public MediaLibraryId Id => MediaLibraryIds.PlaylistMediaLibraryId;

    // The cache holds immutable snapshots, not the live Playlist entity. Freezing on the lane (at every
    // write site below) and reading the frozen value is what makes GetPlaylist/SearchPlaylists lock-free
    // and safe from any thread: the remote search reader can never enumerate a track list a UI-thread
    // refresh is mutating, because the mutable entity never enters this dictionary. See docs/message-bus.md.
    private ConcurrentDictionary<PlaylistId, PlaylistSnapshot> Playlists { get; } = new();

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _loadCts.Cancel();
        return Task.CompletedTask;
    }

    // ISmartPlaylistRefresher: re-run a smart playlist's query so opening or selecting it reflects the
    // current library and starts on the fresh set, returning a fresh frozen snapshot. The query runs on a
    // private detached Playlist so nothing shared is mutated off the lane — the whole point of the boundary.
    // A manual playlist keeps its stored rows, so its snapshot is returned unchanged. Track FilePaths are
    // not resolved here — the engine resolves the playing track and its preload neighbour on demand at the
    // load/preroll boundary, so opening a playlist touches no album data.
    public async Task<TrackCollectionSnapshot> RefreshAsync(TrackCollectionSnapshot playlist)
    {
        var snapshot = (PlaylistSnapshot)playlist;
        if (!snapshot.IsSmart)
        {
            return snapshot;
        }

        var fresh = snapshot.ToPlaylist();
        await MaterializeSmartPlaylistAsync(fresh);
        return PlaylistSnapshot.From(fresh);
    }

    public PlaylistSnapshot GetPlaylist(PlaylistId id)
        => Playlists[id];

    public IEnumerable<PlaylistSnapshot> SearchPlaylists(string query)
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

                // Display only — rows render from their stored columns. Paths are warmed in the background
                // below so the load doesn't block on resolving every track of every playlist.
                await MaterializeSmartPlaylistAsync(playlist);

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

            // Hydrate a detached Playlist from the immutable command payload — the live entity is born and
            // dies on this lane, never crossing a boundary.
            var playlist = e.Playlist.ToPlaylist();
            await playlistRepository.AddOrUpdateAsync(playlist);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();

            // A smart playlist is saved as a query with no stored tracks, so run it now to populate the
            // instance before freezing — otherwise the editor list and the main grid show it empty until
            // the next full load. FilePaths are resolved lazily at playback.
            await MaterializeSmartPlaylistAsync(playlist);
            var snapshot = PlaylistSnapshot.From(playlist);
            Playlists.TryAdd(playlist.Id, snapshot);

            _messageBus.Publish(new PlaylistAddedEvent(snapshot));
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

            // Hydrate a detached Playlist from the immutable payload; AddOrUpdateAsync reads the existing row
            // to diff its tracks and reports whether this was an insert, so no separate existence query is
            // needed to choose the event below.
            var playlist = e.Playlist.ToPlaylist();
            var inserted = await playlistRepository.AddOrUpdateAsync(playlist);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();

            // Re-run a smart playlist's query so an edited definition refreshes its tracks in place.
            await MaterializeSmartPlaylistAsync(playlist);
            var snapshot = PlaylistSnapshot.From(playlist);

            if (inserted)
            {
                Playlists.TryAdd(playlist.Id, snapshot);
                _messageBus.Publish(new PlaylistAddedEvent(snapshot));
            }
            else
            {
                Playlists[playlist.Id] = snapshot;
                _messageBus.Publish(new PlaylistUpdatedEvent(snapshot));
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
        => ReloadPlaylistAsync(e.Id);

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

        // A reloaded row came straight from the DB with its display columns; a smart playlist still needs
        // its query run. FilePaths are resolved lazily at playback.
        await MaterializeSmartPlaylistAsync(current);
        var isNew = !Playlists.ContainsKey(id);
        var snapshot = PlaylistSnapshot.From(current);
        Playlists[id] = snapshot;

        // A playlist we'd never seen (an external create) has to be announced as an addition so the
        // grid and editor list it; for one already on screen, an update refreshes it in place.
        // PlaylistsAddedEvent (not PlaylistAddedEvent) is used so a create from another client doesn't
        // hijack the desktop's current selection.
        if (isNew)
        {
            _messageBus.Publish(new PlaylistsAddedEvent([snapshot]));
        }
        else
        {
            _messageBus.Publish(new PlaylistUpdatedEvent(snapshot));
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
                    var snapshot = PlaylistSnapshot.From(updated);
                    Playlists[playlistId] = snapshot;
                    _messageBus.Publish(new PlaylistUpdatedEvent(snapshot));
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove orphaned tracks from playlists");
        }
    }

    // A smart playlist stores a query, not tracks: run it now to produce its rows — keys plus denormalised
    // display facts — as transient PlaylistTracks. Re-running on each load/refresh is what makes a smart
    // playlist track the library. A manual playlist (no definition) is left untouched. A failed query
    // yields an empty list rather than breaking the load.
    private async Task MaterializeSmartPlaylistAsync(Playlist playlist)
    {
        // Every load/refresh path funnels through here, so this is the one place to re-establish the
        // built-in flag by id — a built-in that was persisted in an older build returns from the database
        // without it, and the editor would otherwise let the user rename or delete it.
        playlist.IsBuiltIn = _builtIns.IsBuiltIn(playlist.Id);

        var definition = SmartPlaylistSerializer.Deserialize(playlist.SmartRules);
        if (definition is null)
        {
            return;
        }

        try
        {
            var rows = await _smartEngine.ExecuteAsync(definition);
            playlist.SyncTracks(rows
                .Select(r => new PlaylistTrack(r.SourceId, r.TrackId)
                {
                    Name = r.Name,
                    ArtistName = r.ArtistName,
                    AlbumName = r.AlbumName,
                    DurationTicks = r.DurationTicks
                })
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

            await MaterializeSmartPlaylistAsync(playlist);
        }

        AddAndPublishPlaylists([.. builtIns]);
    }

    private void AddAndPublishPlaylists(params List<Playlist> playlists)
    {
        var snapshots = new List<PlaylistSnapshot>(playlists.Count);
        foreach (var playlist in playlists)
        {
            var snapshot = PlaylistSnapshot.From(playlist);
            Playlists.TryAdd(playlist.Id, snapshot);
            snapshots.Add(snapshot);
        }

        _messageBus.Publish(new PlaylistsAddedEvent([.. snapshots]));
    }
}