// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;
using Audora.Services.Subsonic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Playlist.Plugin.Models;
using Playlist.Plugin.Repository;

namespace Playlist.Plugin.Subsonic;

public class SubsonicPlaylistService : ISubsonicPlaylistService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public SubsonicPlaylistService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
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

    public async Task<SubsonicPlaylistSummary> CreatePlaylistAsync(string name, IReadOnlyList<string> songIds)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var tracks = await ResolveTracksAsync(context, songIds);

        var playlist = new Models.Playlist(name);
        var playlistTracks = tracks
            .Select((t, i) => new PlaylistTrack(t) { Index = i })
            .ToList();
        playlist.SyncTracks(playlistTracks);

        await repo.AddOrUpdateAsync(playlist);

        return new SubsonicPlaylistSummary(playlist.Id.ToString(), playlist.Name, playlist.PlaylistTracks.Count);
    }

    public async Task UpdatePlaylistAsync(string playlistId, IReadOnlyList<string> songIdsToAdd)
    {
        if (!PlaylistId.TryParse(playlistId, out var id))
        {
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlaylistContext>();
        var repo = scope.ServiceProvider.GetRequiredService<PlaylistRepository>();

        var playlist = await repo.GetPlaylistByIdAsync(id);
        if (playlist is null)
        {
            return;
        }

        var newTracks = await ResolveTracksAsync(context, songIdsToAdd);

        var existing = playlist.PlaylistTracks
            .OrderBy(pt => pt.Index)
            .ToList();

        var nextIndex = existing.Count > 0 ? existing.Max(pt => pt.Index) + 1 : 0;

        var appended = existing
            .Concat(newTracks.Select((t, i) => new PlaylistTrack(t) { Index = nextIndex + i }))
            .ToList();

        playlist.SyncTracks(appended);
        await repo.AddOrUpdateAsync(playlist);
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
    }

    private static async Task<List<Track>> ResolveTracksAsync(PlaylistContext context, IReadOnlyList<string> songIds)
    {
        var trackIds = songIds
            .Select(s => TrackId.TryParse(s, out var tid) ? (TrackId?)tid : null)
            .Where(t => t.HasValue)
            .Select(t => t!.Value)
            .ToList();

        return await context.Set<Track>()
            .Where(t => trackIds.Contains(t.Id))
            .AsNoTracking()
            .ToListAsync();
    }
}