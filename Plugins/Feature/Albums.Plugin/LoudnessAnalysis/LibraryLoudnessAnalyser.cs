// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Albums.Plugin.Data.Repository;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.LoudnessAnalysis;

// The album plugin's contribution to a library-wide loudness sweep. It subscribes to the host's
// AnalyseLibraryLoudnessRequestedEvent (the "Analyse library loudness" button) and submits one workflow that
// deep-analyses every album — one group per album, so each album's gain is combined across its own tracks.
// Retro would subscribe to the same command with its own enumeration; the requester names no source.
//
// SubscribeAsync (not fire-and-forget) so the bus serialises the enumeration + submission on its lane.
internal sealed class LibraryLoudnessAnalyser(
    IServiceScopeFactory scopeFactory,
    IMediaPoolService mediaPoolService,
    IWorkflowEngine engine,
    ILoudnessService loudnessService,
    IMemoryMessageBus messageBus) : IHostedService
{
    private IDisposable? _subscription;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _subscription = messageBus.SubscribeAsync<AnalyseLibraryLoudnessRequestedEvent>(_ => AnalyseLibraryAsync());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription?.Dispose();
        return Task.CompletedTask;
    }

    private async Task AnalyseLibraryAsync()
    {
        List<AlbumEntity> albums;
        using (var scope = scopeFactory.CreateScope())
        {
            albums = await scope.ServiceProvider.GetRequiredService<IAlbumRepository>().GetAllAlbumsAsync();
        }

        var pools = await mediaPoolService.GetAllAsync();
        var poolRootById = pools.ToDictionary(p => p.Id, p => p.RootPath);

        var parameters = BuildParameters(albums, poolRootById, LoudnessResume.NeedsDeep(loudnessService));
        if (parameters is null)
        {
            return;
        }

        await engine.SubmitAsync(new WorkflowDefinition(
            "Analyse library loudness",
            [new WorkflowNodeDefinition(AnalyseLoudnessNodeParameters.NodeName, parameters)]));
    }

    // Builds one group per album that still needs analysis across the library, each resolved under its own
    // pool. An album already fully deep-analysed is dropped (needsDeep), so a re-run resumes rather than
    // restarting. Null when nothing needs analysing. Static and side-effect-free so it is unit-tested directly.
    internal static AnalyseLoudnessNodeParameters? BuildParameters(
        IReadOnlyList<AlbumEntity> albums,
        IReadOnlyDictionary<MediaPoolId, string> poolRootById,
        Func<TrackId, bool> needsDeep)
    {
        var groups = albums
            .Select(album => AlbumLoudnessGroups.ForAlbum(
                album, poolRootById.GetValueOrDefault(album.MediaPoolId), needsDeep))
            .OfType<LoudnessAnalysisGroup>()
            .ToImmutableArray();

        return groups.Length == 0 ? null : new AnalyseLoudnessNodeParameters(groups);
    }
}
