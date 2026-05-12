// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Albums;
using Album.Plugin.Data.Repository;
using Album.Plugin.MediaScan;
using Album.Plugin.Tracks;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tools.DurationFix;

public sealed class FixDurationsAction(
    DurationFixService fixService,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus) : IAlbumContextAction
{
    public string Label => "Fix track durations";
    public MaterialIconKind? IconKind => MaterialIconKind.ClockEdit;

    public bool CanExecute(Models.AlbumContextInfo album)
    {
        return true;
    }

    public void Execute(Models.AlbumContextInfo album)
    {
        _ = RunAsync(album);
    }

    private async Task RunAsync(Models.AlbumContextInfo albumInfo)
    {
        Models.Album? album;
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            album = await repo.GetAlbumByIdAsync(albumInfo.Id);
        }

        if (album is null || album.Tracks.Count == 0)
        {
            return;
        }

        var allPools = await mediaPoolService.GetAllAsync();
        var poolsById = allPools.ToDictionary(p => p.Id,
            p => new MediaPool { Id = p.Id, Name = p.Name, RootPath = p.RootPath });

        var poolRoot = albumInfo.MediaPoolId.HasValue &&
                       poolsById.TryGetValue(albumInfo.MediaPoolId.Value, out var selectedPool)
            ? selectedPool.RootPath
            : null;

        var tracks = album.Tracks
            .Select(t =>
            {
                var absPath = !Path.IsPathRooted(t.FilePath) && poolRoot is not null
                    ? Path.Combine(poolRoot, t.FilePath)
                    : t.FilePath;
                return (t.Id, AbsolutePath: absPath, t.Duration, t.Name);
            })
            .ToList();

        var vm = new FixDurationsViewModel { TotalCount = tracks.Count };

        await FixDurationsDialog.ShowAsync(vm, (progress, ct) => fixService.FixAsync(tracks, progress, ct));

        if (vm.FixedCount > 0)
        {
            Models.Album? updated;
            using (var scope = scopeFactory.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
                updated = await repo.GetAlbumByIdAsync(albumInfo.Id);
            }

            if (updated is not null)
            {
                foreach (var track in updated.Tracks)
                {
                    if (track.MediaPoolId.HasValue && poolsById.TryGetValue(track.MediaPoolId.Value, out var pool))
                    {
                        track.FilePath = Path.Combine(pool.RootPath, track.FilePath);
                    }
                }

                var albumPoolId = updated.Tracks.FirstOrDefault(t => t.MediaPoolId.HasValue)?.MediaPoolId;
                if (albumPoolId.HasValue && poolsById.TryGetValue(albumPoolId.Value, out var albumPool))
                {
                    updated.MediaPool = albumPool;
                }

                messageBus.Publish(new AlbumUpdatedEvent(updated));
            }
        }
    }
}