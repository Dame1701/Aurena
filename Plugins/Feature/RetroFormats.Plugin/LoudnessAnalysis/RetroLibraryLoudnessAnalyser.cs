// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RetroFormats.Plugin.Data.Repository;

namespace RetroFormats.Plugin.LoudnessAnalysis;

// The retro plugin's contribution to a library-wide loudness sweep — the retro counterpart of the album
// plugin's LibraryLoudnessAnalyser. It subscribes to the host's AnalyseLibraryLoudnessRequestedEvent (the
// "Analyse library loudness" button) and submits one workflow that deep-analyses every module still needing
// it, one group per module. The requester names no source; retro simply enumerates its own tracks. Absent
// this plugin, retro contributes nothing and the sweep only covers the sources that are present.
//
// SubscribeAsync (not fire-and-forget) so the bus serialises the enumeration + submission on its lane.
internal sealed class RetroLibraryLoudnessAnalyser(
    IServiceScopeFactory scopeFactory,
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
        List<Data.Models.RetroLoudnessTrack> tracks;
        using (var scope = scopeFactory.CreateScope())
        {
            tracks = await scope.ServiceProvider.GetRequiredService<RetroRepository>()
                .GetAllLoudnessTracksAsync();
        }

        var parameters = RetroLoudnessGroups.Build(tracks, RetroLoudnessResume.NeedsDeep(loudnessService));
        if (parameters is null)
        {
            return;
        }

        await engine.SubmitAsync(new WorkflowDefinition(
            "Analyse retro loudness",
            [new WorkflowNodeDefinition(AnalyseLoudnessNodeParameters.NodeName, parameters)]));
    }
}
