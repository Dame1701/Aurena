// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.Metadata;
using Album.Plugin.Search;
using Album.Plugin.Tracks;
using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.UI;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tools.MergeAlbum;

public sealed class MergeAlbumAction(
    ISearchService searchService,
    IServiceScopeFactory scopeFactory,
    IAlbumArtworkCacheService artworkCache,
    IMediaPoolService mediaPoolService,
    ISidecarService sidecarService,
    IMergeAlbumService mergeService,
    IMemoryMessageBus messageBus) : IAlbumContextAction
{
    public string Label => "Merge album…";
    public MaterialIconKind? IconKind => MaterialIconKind.Merge;

    public bool CanExecute(Models.AlbumContextInfo album) => true;

    public void Execute(Models.AlbumContextInfo album)
    {
        _ = RunAsync(album);
    }

    private async Task RunAsync(Models.AlbumContextInfo sourceInfo)
    {
        var targetId = await AlbumSearchDialog.ShowAsync(sourceInfo.Id, searchService, scopeFactory, artworkCache);
        if (targetId is null)
        {
            return;
        }

        Models.Album? source, target;
        using (var scope = scopeFactory.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAlbumRepository>();
            source = await repo.GetAlbumByIdAsync(sourceInfo.Id);
            target = await repo.GetAlbumByIdAsync(targetId.Value);
        }

        if (source is null || target is null || source.Tracks.Count == 0)
        {
            return;
        }

        var allPools = await mediaPoolService.GetAllAsync();
        var poolRoots = allPools.ToDictionary(p => p.Id, p => p.RootPath);

        string? sourcePoolRoot = source.MediaPoolId.HasValue && poolRoots.TryGetValue(source.MediaPoolId.Value, out var sr) ? sr : null;
        string? targetPoolRoot = target.MediaPoolId.HasValue && poolRoots.TryGetValue(target.MediaPoolId.Value, out var tr) ? tr : null;

        string AbsPath(string filePath, string? poolRoot) =>
            !Path.IsPathRooted(filePath) && poolRoot is not null
                ? Path.Combine(poolRoot, filePath)
                : filePath;

        var firstSourcePath = source.Tracks.FirstOrDefault()?.FilePath;
        var firstTargetPath = target.Tracks.FirstOrDefault()?.FilePath;

        if (firstSourcePath is null || firstTargetPath is null)
        {
            return;
        }

        var sourceAbsDir = Path.GetDirectoryName(AbsPath(firstSourcePath, sourcePoolRoot)) ?? string.Empty;
        var targetAbsDir = Path.GetDirectoryName(AbsPath(firstTargetPath, targetPoolRoot)) ?? string.Empty;

        var albumSidecar = await sidecarService.ReadAlbumAsync(sourceAbsDir);

        // The new merged directory starts empty; source tracks are copied with their existing
        // filenames, so those names are the initial conflict set for target track validation.
        var sourceExistingFiles = source.Tracks
            .Select(t => Path.GetFileName(AbsPath(t.FilePath, sourcePoolRoot)))
            .Where(f => !string.IsNullOrEmpty(f))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sourceTracks = new List<MergeTrackViewModel>();
        foreach (var t in source.Tracks.OrderBy(t => t.DiscNumber).ThenBy(t => t.Index))
        {
            var abs = AbsPath(t.FilePath, sourcePoolRoot);
            var sc = await sidecarService.ReadAsync(abs);
            sourceTracks.Add(new MergeTrackViewModel(abs, isFromSource: true)
            {
                TrackNumber = sc?.TrackNumber > 0 ? sc.TrackNumber : (uint)Math.Max(1, t.Index),
                DiscNumber = sc?.DiscNumber > 0 ? sc.DiscNumber : (uint)Math.Max(1, t.DiscNumber),
                TrackName = !string.IsNullOrEmpty(sc?.Title) ? sc!.Title : t.Name,
            });
        }

        var targetTracks = new List<MergeTrackViewModel>();
        foreach (var t in target.Tracks.OrderBy(t => t.DiscNumber).ThenBy(t => t.Index))
        {
            var abs = AbsPath(t.FilePath, targetPoolRoot);
            var sc = await sidecarService.ReadAsync(abs);
            targetTracks.Add(new MergeTrackViewModel(abs, isFromSource: false)
            {
                TrackNumber = sc?.TrackNumber > 0 ? sc.TrackNumber : (uint)Math.Max(1, t.Index),
                DiscNumber = sc?.DiscNumber > 0 ? sc.DiscNumber : (uint)Math.Max(1, t.DiscNumber),
                TrackName = !string.IsNullOrEmpty(sc?.Title) ? sc!.Title : t.Name,
            });
        }

        var trackItems = new List<object>();
        trackItems.Add(new MergeSectionHeaderViewModel("First Album", sourceTracks));
        trackItems.AddRange(sourceTracks);
        trackItems.Add(new MergeSectionHeaderViewModel("Second Album", targetTracks));
        trackItems.AddRange(targetTracks);

        var mergeVm = new MergeAlbumViewModel(
            albumName: !string.IsNullOrEmpty(albumSidecar?.ReleaseName) ? albumSidecar!.ReleaseName : source.Name,
            artist: !string.IsNullOrEmpty(albumSidecar?.ArtistName) ? albumSidecar!.ArtistName : source.Artist,
            year: !string.IsNullOrEmpty(albumSidecar?.ReleaseDate)
                ? albumSidecar!.ReleaseDate
                : source.Year > 0 ? source.Year.ToString() : string.Empty,
            tracks: trackItems,
            sourceExistingFileNames: sourceExistingFiles);

        var newDir = await MergeAlbumDialog.ShowAsync(mergeVm, async (vm, progress) =>
            await mergeService.MergeAsync(
                sourceAbsDir,
                targetAbsDir,
                vm.Tracks.OfType<MergeTrackViewModel>().ToList(),
                vm.AlbumName,
                vm.Artist,
                vm.Year,
                progress));

        if (newDir is null)
        {
            return;
        }

        if (source.MediaPoolId.HasValue)
        {
            messageBus.Publish(new AlbumMergeCompletedEvent(newDir, source.MediaPoolId.Value));
        }
    }
}
