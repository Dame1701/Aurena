// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tools.DurationFix;

internal sealed class FixDurationsAction(
    IDurationFixService fixService,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    ILogger<FixDurationsAction> logger) : IAlbumContextAction
{
    public string Label => "Fix track durations";
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.Clock;

    public int Order => 60;

    public bool CanExecute(Models.AlbumContextInfo album)
        => true;

    public void Execute(Models.AlbumContextInfo album)
    {
        FireAndForget.Run(() => RunAsync(album), logger);
    }

    private async Task RunAsync(Models.AlbumContextInfo albumInfo)
    {
        Models.Album? album;
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            album = await repo.GetAlbumByIdAsync(albumInfo.Id);
        }

        if (album is null || album.Tracks.Count == 0)
        {
            return;
        }

        var allPools = await mediaPoolService.GetAllAsync();
        var poolsById = allPools.ToDictionary(p => p.Id,
            p => new MediaPool
            {
                Id = p.Id,
                Name = p.Name,
                RootPath = p.RootPath
            });

        var poolRoot = albumInfo.MediaPoolId.HasValue &&
                       poolsById.TryGetValue(albumInfo.MediaPoolId.Value, out var selectedPool)
            ? selectedPool.RootPath
            : null;

        var tracks = album.Tracks
            .Select(t =>
            {
                var absPath = poolRoot is not null
                    ? FileUtilities.ToAbsolutePath(poolRoot, t.FilePath)
                    : t.FilePath;
                return (t.Id, AbsolutePath: absPath, t.Duration, t.Name);
            })
            .ToList();

        var vm = new FixDurationsViewModel
        {
            TotalCount = tracks.Count
        };

        await FixDurationsDialog.ShowAsync(vm, (progress, ct) => fixService.FixAsync(tracks, progress, ct));

        if (vm.FixedCount > 0)
        {
            Models.Album? updated;
            using (var scope = scopeFactory.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
                updated = await repo.GetAlbumByIdAsync(albumInfo.Id);
            }

            if (updated is not null)
            {
                if (poolsById.TryGetValue(updated.MediaPoolId, out var albumPool))
                {
                    updated.MediaPool = albumPool;
                }

                messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(updated)));
            }
        }
    }
}