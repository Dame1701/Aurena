// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Albums;

/// <summary>
///     Contributes every album-domain node to the engine's registry at boot (§7) — the relocation pair
///     (pointer-flip, cleanup) and the producing pair (db-store, finalise) that CD rip and future importers
///     drive by logical name. The generic copy node lives in the engine; only these album-specific steps live
///     here. Factories resolve from the executor's per-workflow scope.
/// </summary>
internal sealed class AlbumWorkflowNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry)
    {
        registry.Register(
            AlbumPointerFlipNode.LogicalName,
            new WorkflowNodeDisplay(
                "Update location",
                "Point the album's tracks at their new folder",
                "MapPin"),
            sp => new AlbumPointerFlipNode(
                sp.GetRequiredService<IAlbumRepository>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<ITrackIdentificationService>(),
                sp.GetRequiredService<ILogger<AlbumPointerFlipNode>>()));

        registry.Register(
            AlbumCleanupNode.LogicalName,
            new WorkflowNodeDisplay(
                "Clean up",
                "Remove the album's old folder once the move has landed",
                "Broom"),
            sp => new AlbumCleanupNode(
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IAlbumFolderSyncService>()));

        // The producing pair (§9.3): db-store claims a folder for an album a workflow is about to create,
        // finalise reconciles it once the files have landed. Registered here rather than in the producing
        // plugin because the album row is Album.Plugin's to write — producers (CD rip, import) submit them by
        // logical name and need no reference to us.
        registry.Register(
            AlbumDbStoreNode.LogicalName,
            new WorkflowNodeDisplay(
                "Create album",
                "Create the album row and claim its folder",
                "FloppyDisk"),
            sp => new AlbumDbStoreNode(
                sp.GetRequiredService<IAlbumRepository>(),
                sp.GetRequiredService<IUnitOfWork<AlbumContext>>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<ISidecarService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<ILogger<AlbumDbStoreNode>>()));

        registry.Register(
            AlbumFinaliseNode.LogicalName,
            new WorkflowNodeDisplay(
                "Finalise",
                "Reconcile the album once its files have landed",
                "CheckCircle"),
            sp => new AlbumFinaliseNode(
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<ILogger<AlbumFinaliseNode>>()));
    }
}
