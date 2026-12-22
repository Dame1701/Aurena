// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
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

    public bool CanExecute(AlbumContextInfo album)
        => true;

    public void Execute(AlbumContextInfo album)
    {
        FireAndForget.Run(() => RunAsync(album), logger);
    }

    private async Task RunAsync(AlbumContextInfo albumInfo)
    {
        Models.Album? album;
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
            album = await repo.GetAlbumByIdReadOnlyAsync(albumInfo.Id);
        }

        if (album is null || album.Tracks.Count == 0)
        {
            return;
        }

        var allPools = await mediaPoolService.GetAllAsync();
        var poolsById = allPools.ToDictionary(p => p.Id);

        if (!poolsById.TryGetValue(album.MediaPoolId, out var albumPool))
        {
            logger.LogWarning("Not fixing durations for {Album}: its media pool no longer exists", album.Name);
            return;
        }

        var tracks = album.Tracks
            .Select(t => (t.Id, AbsolutePath: FileUtilities.ToAbsolutePath(albumPool.RootPath, t.FilePath), t.Duration, t.Name))
            .ToList();

        var vm = new FixDurationsViewModel
        {
            TotalCount = tracks.Count
        };

        await FixDurationsDialog.ShowAsync(vm, (progress, ct) => fixService.FixAsync(tracks, progress, ct), logger);

        if (vm.FixedCount > 0 || vm.IsFailed)
        {
            Models.Album? updated;
            using (var scope = scopeFactory.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
                updated = await repo.GetAlbumByIdReadOnlyAsync(albumInfo.Id);
            }

            if (updated is not null)
            {
                updated.MediaPool = albumPool;
                messageBus.Publish(new AlbumUpdatedEvent(Models.AlbumSnapshot.From(updated)));
            }
        }
    }
}