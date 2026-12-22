// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Events;
using Albums.Plugin.Search;
using Albums.Plugin.Albums;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tools.MergeAlbum;

internal sealed class MergeAlbumAction(
    IAlbumSearch searchService,
    IServiceScopeFactory scopeFactory,
    IAlbumArtworkCacheService artworkCache,
    IMediaPoolService mediaPoolService,
    MergePlanBuilder planBuilder,
    IMergeAlbumService mergeService,
    IMemoryMessageBus messageBus,
    ILogger<MergeAlbumAction> logger) : IAlbumContextAction
{
    public string Label => "Merge album…";
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.ArrowsMerge;

    public int Order => 40;

    public bool CanExecute(AlbumContextInfo album)
        => true;

    public void Execute(AlbumContextInfo album)
    {
        FireAndForget.Run(() => RunAsync(album), logger);
    }

    private async Task RunAsync(AlbumContextInfo sourceInfo)
    {
        var targetIds = await AlbumSearchDialog.ShowAsync(sourceInfo.Id, searchService, scopeFactory, artworkCache, logger);
        if (targetIds.Count == 0)
        {
            return;
        }

        Models.Album? source;
        var targets = new List<Models.Album>();
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumReader>();
            source = await repo.GetAlbumByIdReadOnlyAsync(sourceInfo.Id);
            foreach (var id in targetIds)
            {
                var t = await repo.GetAlbumByIdReadOnlyAsync(id);
                if (t is not null)
                {
                    targets.Add(t);
                }
            }
        }

        if (source is null || targets.Count == 0 || source.Tracks.Count == 0)
        {
            return;
        }

        var allPools = await mediaPoolService.GetAllAsync();
        var plan = await planBuilder.BuildAsync(source, targets, allPools.ToDictionary(p => p.Id, p => p.RootPath));
        if (plan is null)
        {
            return;
        }

        var newDir = await MergeAlbumDialog.ShowAsync(new MergeAlbumViewModel(plan), mergeService.MergeAsync, logger);

        if (newDir is null)
        {
            return;
        }

        messageBus.Publish(new AlbumMergeCompletedEvent(newDir, source.MediaPoolId));
    }
}