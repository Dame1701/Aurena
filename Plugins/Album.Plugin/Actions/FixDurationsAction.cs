// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Events;
using Album.Plugin.UI.Dialogs;
using Album.Plugin.Data.Models;
using Models = Album.Plugin.Data.Models;
using Album.Plugin.Data.Repository;
using Album.Plugin.Services;
using Audora.Core.MessageBus;
using Audora.UI;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Actions;

public sealed class FixDurationsAction(
    DurationFixService fixService,
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus) : IAlbumContextAction
{
    public string Label => "Fix track durations";
    public MaterialIconKind? IconKind => MaterialIconKind.ClockEdit;

    public bool CanExecute(AlbumContextInfo album)
    {
        return true;
    }

    public void Execute(AlbumContextInfo album)
    {
        _ = RunAsync(album);
    }

    private async Task RunAsync(AlbumContextInfo albumInfo)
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

        string? poolRoot = null;
        if (albumInfo.MediaPoolId.HasValue)
        {
            var pools = await mediaPoolService.GetAllAsync();
            poolRoot = pools.FirstOrDefault(p => p.Id == albumInfo.MediaPoolId.Value)?.RootPath;
        }

        var tracks = album.Tracks
            .Select(t =>
            {
                var absPath = !Path.IsPathRooted(t.FilePath) && poolRoot is not null
                    ? Path.Combine(poolRoot, t.FilePath)
                    : t.FilePath;
                return (t.Id, AbsolutePath: absPath, t.Duration, t.Name);
            })
            .ToList();

        var vm = new FixDurationsViewModel();
        vm.TotalCount = tracks.Count;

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
                messageBus.Publish(new AlbumUpdatedEvent(updated));
            }
        }
    }
}