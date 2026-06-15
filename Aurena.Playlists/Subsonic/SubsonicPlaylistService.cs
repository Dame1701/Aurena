// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.Subsonic;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Playlists.Events;
using Aurena.Playlists.Models;
using Aurena.Playlists.Repository;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Playlists.Subsonic;

public class SubsonicPlaylistService : ISubsonicPlaylistService
{
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Dictionary<string, ITrackSource> _trackSources;

    public SubsonicPlaylistService(
        IServiceScopeFactory scopeFactory, IEnumerable<ITrackSource> trackSources, IMemoryMessageBus messageBus)
    {
        _scopeFactory = scopeFactory;
        _trackSources = trackSources.ToDictionary(ts => ts.SourceId);
        _messageBus = messageBus;
    }

    public async Task<IReadOnlyList<SubsonicPlaylistSummary>> GetPlaylistsAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlists = await repo.GetAllPlaylistsAsync();
        return playlists
            .Select(p => new SubsonicPlaylistSummary(p.Id.ToString(), p.Name, p.PlaylistTracks.Count))
            .ToList();
    }

    public async Task<SubsonicPlaylistDetail?> GetPlaylistAsync(string playlistId)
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

        return new SubsonicPlaylistDetail(playlist.Id.ToString(), playlist.Name, songIds.Count, songIds);
    }

    public async Task<SubsonicPlaylistSummary> CreatePlaylistAsync(string name, IReadOnlyList<string> songIds)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlistTracks = await ResolveToPlaylistTracksAsync(songIds);
        var playlist = new Playlist(name);
        playlist.SyncTracks(playlistTracks);

        await repo.AddOrUpdateAsync(playlist);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<PlaylistContext>>().SaveChangesAsync();
        _messageBus.Publish(new PlaylistChangedExternallyEvent(playlist.Id));

        return new SubsonicPlaylistSummary(playlist.Id.ToString(), playlist.Name, playlist.PlaylistTracks.Count);
    }

    public async Task UpdatePlaylistAsync(string playlistId, IReadOnlyList<string> songIdsToAdd)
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
        var newTracks = await ResolveToPlaylistTracksAsync(songIdsToAdd);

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

    private async Task<List<PlaylistTrack>> ResolveToPlaylistTracksAsync(IReadOnlyList<string> songIds)
    {
        if (!_trackSources.TryGetValue("album", out var albumSource))
        {
            return [];
        }

        var resolved = await albumSource.ResolveManyAsync(songIds);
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
                result.Add(new PlaylistTrack(track.SourceId, track.Id.ToString())
                {
                    Index = index++,
                    ResolvedTrack = track
                });
            }
        }

        return result;
    }
}