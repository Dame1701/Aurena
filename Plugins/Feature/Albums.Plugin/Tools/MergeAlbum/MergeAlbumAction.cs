// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Metadata;
using Albums.Plugin.Search;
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
    ISearchService searchService,
    IServiceScopeFactory scopeFactory,
    IAlbumArtworkCacheService artworkCache,
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    IMergeAlbumService mergeService,
    IMemoryMessageBus messageBus,
    ILogger<MergeAlbumAction> logger) : IAlbumContextAction
{
    public string Label => "Merge album…";
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.ArrowsMerge;

    public int Order => 40;

    public bool CanExecute(Models.AlbumContextInfo album)
        => true;

    public void Execute(Models.AlbumContextInfo album)
    {
        FireAndForget.Run(() => RunAsync(album), logger);
    }

    private async Task RunAsync(Models.AlbumContextInfo sourceInfo)
    {
        var targetIds = await AlbumSearchDialog.ShowAsync(sourceInfo.Id, searchService, scopeFactory, artworkCache);
        if (targetIds.Count == 0)
        {
            return;
        }

        Models.Album? source;
        var targets = new List<Models.Album>();
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            source = await repo.GetAlbumByIdAsync(sourceInfo.Id);
            foreach (var id in targetIds)
            {
                var t = await repo.GetAlbumByIdAsync(id);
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
        var poolRoots = allPools.ToDictionary(p => p.Id, p => p.RootPath);

        string AbsPath(string filePath, string? poolRoot)
        {
            return poolRoot is not null ? FileUtilities.ToAbsolutePath(poolRoot, filePath) : filePath;
        }

        string? PoolRoot(Models.Album a)
        {
            return poolRoots.TryGetValue(a.MediaPoolId, out var r) ? r : null;
        }

        var sourcePoolRoot = PoolRoot(source);
        var firstSourcePath = source.Tracks.FirstOrDefault()?.FilePath;
        if (firstSourcePath is null)
        {
            return;
        }

        var sourceAbsDir = Path.GetDirectoryName(AbsPath(firstSourcePath, sourcePoolRoot)) ?? string.Empty;
        var albumSidecar = await sidecarService.ReadAlbumAsync(sourceAbsDir);

        var sourceExistingFiles = source.Tracks
            .Select(t => Path.GetFileName(AbsPath(t.FilePath, sourcePoolRoot)))
            .Where(f => !string.IsNullOrEmpty(f))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sourceTracks = new List<MergeTrackViewModel>();
        foreach (var t in source.Tracks.OrderBy(t => t.DiscNumber).ThenBy(t => t.Index))
        {
            var abs = AbsPath(t.FilePath, sourcePoolRoot);
            var sc = await sidecarService.ReadAsync(abs);
            sourceTracks.Add(new MergeTrackViewModel(abs, true)
            {
                TrackNumber = sc?.TrackNumber > 0 ? sc.TrackNumber : (uint)Math.Max(1, t.Index),
                DiscNumber = 1,
                TrackName = !string.IsNullOrEmpty(sc?.Title) ? sc!.Title : t.Name
            });
        }

        var sourceLabel = !string.IsNullOrEmpty(albumSidecar?.ReleaseName) ? albumSidecar!.ReleaseName : source.Name;
        var trackItems = new List<object>
        {
            new MergeSectionHeaderViewModel(sourceLabel, sourceTracks)
        };
        trackItems.AddRange(sourceTracks);

        var additionalDirs = new List<string>();
        var nextDisc = 2u;
        foreach (var target in targets)
        {
            var targetPoolRoot = PoolRoot(target);
            var firstTargetPath = target.Tracks.FirstOrDefault()?.FilePath;
            if (firstTargetPath is null)
            {
                continue;
            }

            var targetAbsDir = Path.GetDirectoryName(AbsPath(firstTargetPath, targetPoolRoot)) ?? string.Empty;
            additionalDirs.Add(targetAbsDir);

            var disc = nextDisc++;
            var targetTracks = new List<MergeTrackViewModel>();
            foreach (var t in target.Tracks.OrderBy(t => t.DiscNumber).ThenBy(t => t.Index))
            {
                var abs = AbsPath(t.FilePath, targetPoolRoot);
                var sc = await sidecarService.ReadAsync(abs);
                targetTracks.Add(new MergeTrackViewModel(abs, false)
                {
                    TrackNumber = sc?.TrackNumber > 0 ? sc.TrackNumber : (uint)Math.Max(1, t.Index),
                    DiscNumber = disc,
                    TrackName = !string.IsNullOrEmpty(sc?.Title) ? sc!.Title : t.Name
                });
            }

            trackItems.Add(new MergeSectionHeaderViewModel(target.Name, targetTracks));
            trackItems.AddRange(targetTracks);
        }

        var baseName = !string.IsNullOrEmpty(albumSidecar?.ReleaseName) ? albumSidecar!.ReleaseName : source.Name;

        var mergeVm = new MergeAlbumViewModel(
            $"{baseName} (merged)",
            !string.IsNullOrEmpty(albumSidecar?.ArtistName) ? albumSidecar!.ArtistName : source.Artist,
            !string.IsNullOrEmpty(albumSidecar?.ReleaseDate)
                ? albumSidecar.ReleaseDate
                : source.Year > 0
                    ? source.Year.ToString()
                    : string.Empty,
            trackItems,
            sourceExistingFiles);

        var newDir = await MergeAlbumDialog.ShowAsync(mergeVm, async (vm, progress) =>
            await mergeService.MergeAsync(
                sourceAbsDir,
                additionalDirs,
                vm.Tracks.OfType<MergeTrackViewModel>().ToList(),
                vm.AlbumName,
                vm.Artist,
                vm.Year,
                progress), logger);

        if (newDir is null)
        {
            return;
        }

        messageBus.Publish(new AlbumMergeCompletedEvent(newDir, source.MediaPoolId));
    }
}