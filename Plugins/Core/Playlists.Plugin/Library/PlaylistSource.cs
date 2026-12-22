// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Data.Repository;
using Playlists.Plugin.Events;

namespace Playlists.Plugin.Library;

internal class PlaylistSource : IPlaylistSource
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Dictionary<SourceId, ITrackSource> _trackSources;

    public PlaylistSource(
        IServiceScopeFactory scopeFactory, IEnumerable<ITrackSource> trackSources, IMemoryMessageBus messageBus)
    {
        _scopeFactory = scopeFactory;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _messageBus = messageBus;
    }

    public async Task<IReadOnlyList<PlaylistSummary>> GetPlaylistsAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlists = await repo.GetAllPlaylistsAsync();
        return playlists
            .Select(p => new PlaylistSummary(p.Id.ToString(), p.Name, p.PlaylistTracks.Count))
            .ToList();
    }

    public async Task<PlaylistDetail?> GetPlaylistAsync(string playlistId)
    {
        if (!PlaylistId.TryParse(playlistId, out var id))
        {
            return null;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlist = await repo.GetPlaylistByIdAsync(id);
        if (playlist is null)
        {
            return null;
        }

        var songIds = playlist.PlaylistTracks
            .OrderBy(pt => pt.Index)
            .Select(pt => pt.TrackId)
            .ToList();

        return new PlaylistDetail(playlist.Id.ToString(), playlist.Name, songIds.Count, songIds);
    }

    public async Task<PlaylistSummary> CreatePlaylistAsync(
        SourceId sourceId, string name, IReadOnlyList<string> songIds)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlistTracks = await ResolveToPlaylistTracksAsync(sourceId, songIds);
        var playlist = new Playlist(name);
        playlist.SyncTracks(playlistTracks);

        await repo.AddOrUpdateAsync(playlist);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
        _messageBus.Publish(new PlaylistChangedExternallyEvent(playlist.Id));

        return new PlaylistSummary(playlist.Id.ToString(), playlist.Name, playlist.PlaylistTracks.Count);
    }

    public async Task UpdatePlaylistAsync(
        SourceId sourceId, string playlistId, IReadOnlyList<string> songIdsToAdd)
    {
        if (!PlaylistId.TryParse(playlistId, out var id))
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlist = await repo.GetPlaylistByIdAsync(id);
        if (playlist is null)
        {
            return;
        }

        var existing = playlist.PlaylistTracks
            .OrderBy(pt => pt.Index)
            .ToList();

        var nextIndex = existing.Count > 0 ? existing.Max(pt => pt.Index) + 1 : 0;
        var newTracks = await ResolveToPlaylistTracksAsync(sourceId, songIdsToAdd);

        for (var i = 0; i < newTracks.Count; i++)
        {
            newTracks[i].Index = nextIndex + i;
        }

        playlist.SyncTracks(existing.Concat(newTracks).ToList());
        await repo.AddOrUpdateAsync(playlist);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
        _messageBus.Publish(new PlaylistChangedExternallyEvent(id));
    }

    public async Task DeletePlaylistAsync(string playlistId)
    {
        if (!PlaylistId.TryParse(playlistId, out var id))
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();
        await repo.DeletePlaylistAsync(id);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
        _messageBus.Publish(new PlaylistChangedExternallyEvent(id));
    }

    private async Task<List<PlaylistTrack>> ResolveToPlaylistTracksAsync(
        SourceId sourceId, IReadOnlyList<string> songIds)
    {
        if (!_trackSources.TryGetValue(sourceId, out var source))
        {
            return [];
        }

        var resolved = await source.ResolveManyAsync(songIds);
        var byId = resolved
            .GroupBy(t => t.Id.ToString())
            .ToDictionary(g => g.Key, g => g.First());

        // Keep the caller's requested order (the batched resolve returns tracks unordered), and skip any
        // id that did not resolve — same contract as the previous per-id loop.
        var result = new List<PlaylistTrack>();
        var index = 0;

        foreach (var songId in songIds)
        {
            if (byId.TryGetValue(songId, out var track))
            {
                var row = PlaylistTrack.Describing(track);
                row.Index = index++;
                result.Add(row);
            }
        }

        return result;
    }
}