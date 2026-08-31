// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.LoudnessAnalysis;

// The album plugin's contribution to the Scan tab's per-pool deep-loudness node: at run time (after the scan
// has reconciled the given pools) it enumerates the albums living in those pools that still need deep
// analysis and hands back one group per album. Policy to the node's mechanism — the node measures whatever
// groups its sources produce and never learns these are albums. Reuses AlbumLoudnessGroups + LoudnessResume,
// so a re-scan resumes rather than re-measuring an already-deep album.
internal sealed class AlbumLoudnessGroupSource(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    ILoudnessService loudnessService) : ILoudnessGroupSource
{
    public SourceId SourceId => AlbumFacetMapper.Source;

    // One album, asked for by name from its context menu. The album id is this source's own scope key — the
    // engine carried it opaquely — and it is resolved here, at run time, so a replayed workflow re-reads the
    // album rather than trusting a group list frozen at submit. Force re-measures an album already deep-
    // analysed, which is exactly what an explicit request means; without it the resume predicate applies and a
    // finished album yields nothing. The group's display label is dropped: this run feeds no Scan-tab found
    // list, and a stray "Analysed" row in a pool nobody is scanning reads as a phantom scan.
    public async Task<LoudnessGroupSet> BuildScopeGroupsAsync(
        LoudnessAnalysisScope scope, CancellationToken cancellationToken)
    {
        if (!AlbumId.TryParse(scope.Key, out var albumId) || albumId == AlbumId.Empty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<AlbumEntity> found;
        using (var serviceScope = scopeFactory.CreateScope())
        {
            found = await serviceScope.ServiceProvider.GetRequiredService<IAlbumRepository>()
                .GetAlbumsByIdsWithTracksAsync([albumId]);
        }

        // Deleted between submit and run — nothing to analyse, which is an outcome, not a fault.
        if (found.FirstOrDefault() is not { } album)
        {
            return LoudnessGroupSet.Empty;
        }

        var needsDeep = scope.Force
            ? _ => true
            : LoudnessResume.NeedsDeep(loudnessService);

        var group = AlbumLoudnessGroups.ForAlbum(
            album, mediaPoolService.GetById(album.MediaPoolId)?.RootPath, needsDeep);

        return group is null
            ? LoudnessGroupSet.Empty
            : new LoudnessGroupSet([
                group with
                {
                    Label = null
                }
            ], album.Tracks.Count);
    }

    public async Task<LoudnessGroupSet> BuildGroupsAsync(
        ImmutableArray<MediaPoolId> pools, CancellationToken cancellationToken)
    {
        if (pools.IsDefaultOrEmpty)
        {
            return LoudnessGroupSet.Empty;
        }

        List<AlbumEntity> inPool;
        using (var scope = scopeFactory.CreateScope())
        {
            inPool = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>()
                .GetAlbumsInPoolsWithTracksAsync(pools);
        }

        var poolRootById = (await mediaPoolService.GetAllAsync()).ToDictionary(p => p.Id, p => p.RootPath);
        var needsDeep = LoudnessResume.NeedsDeep(loudnessService);

        // Drop albums inside an excluded folder (a podcast download area) so the deep pass skips them the same way
        // the file scan does — otherwise a stale album a past scan left behind would be re-measured every run.
        var analysable = inPool
            .Where(album => poolRootById.GetValueOrDefault(album.MediaPoolId) is { } root
                            && !AlbumFolderExclusion.IsInExcludedFolder(root, album.DirectoryPath))
            .ToList();

        var groups = analysable
            .Select(album => AlbumLoudnessGroups.ForAlbum(
                album, poolRootById.GetValueOrDefault(album.MediaPoolId), needsDeep))
            .OfType<LoudnessAnalysisGroup>()
            .ToImmutableArray();

        // Every album track in these pools is analysable, so the eligible total is their whole count — the
        // denominator for the pool's progress, done or not.
        var eligibleTotal = analysable.Sum(album => album.Tracks.Count);

        return new LoudnessGroupSet(groups, eligibleTotal);
    }
}