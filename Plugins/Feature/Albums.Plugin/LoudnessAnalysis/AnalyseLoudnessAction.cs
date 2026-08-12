// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.UI.Common;
using Aurena.UI.Icons;
using Aurena.Workflow.Abstractions;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.LoudnessAnalysis;

// The album context-menu action that deep-analyses one album's loudness. Policy to the engine's mechanism:
// it enumerates the album's tracks, resolves them to absolute files, and hands the generic analyse-loudness
// node a single group (so its album gain is computed across the whole album). Resume-aware: it skips the
// album when every track is already deep-analysed, and otherwise re-measures the whole album (upgrading any
// tag-derived values). Runs as a workflow, so progress and cancel live on the Workflows tab.
internal sealed class AnalyseLoudnessAction(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IWorkflowEngine engine,
    ILoudnessService loudnessService,
    ILogger<AnalyseLoudnessAction> logger) : IAlbumContextAction
{
    public string Label => "Analyse loudness";

    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.SpeakerHigh;

    public bool CanExecute(AlbumContextInfo album) => true;

    public void Execute(AlbumContextInfo album)
    {
        FireAndForget.Run(() => RunAsync(album), logger);
    }

    private async Task RunAsync(AlbumContextInfo albumInfo)
    {
        AlbumEntity? album;
        using (var scope = scopeFactory.CreateScope())
        {
            album = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>()
                .GetAlbumByIdAsync(albumInfo.Id);
        }

        if (album is null)
        {
            return;
        }

        var parameters = BuildParameters(
            album, await ResolvePoolRootAsync(albumInfo.MediaPoolId), LoudnessResume.NeedsDeep(loudnessService));
        if (parameters is null)
        {
            return;
        }

        await engine.SubmitAsync(new WorkflowDefinition(
            $"Analyse loudness — {album.Name}",
            [new WorkflowNodeDefinition(AnalyseLoudnessNodeParameters.NodeName, parameters)]));
    }

    // Builds the node's parameters for the album — one group, so the album gain is combined across all of its
    // tracks — with each file resolved to an absolute path under the pool. Null when the album has no tracks
    // or is already fully deep-analysed (needsDeep). Static and side-effect-free so it is unit-tested directly.
    internal static AnalyseLoudnessNodeParameters? BuildParameters(
        AlbumEntity album, string? poolRoot, Func<TrackId, bool> needsDeep)
    {
        var group = AlbumLoudnessGroups.ForAlbum(album, poolRoot, needsDeep);
        return group is null ? null : new AnalyseLoudnessNodeParameters([group]);
    }

    private async Task<string?> ResolvePoolRootAsync(MediaPoolId? mediaPoolId)
    {
        if (mediaPoolId is null)
        {
            return null;
        }

        var pools = await mediaPoolService.GetAllAsync();
        return pools.FirstOrDefault(p => p.Id == mediaPoolId.Value)?.RootPath;
    }
}