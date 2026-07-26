// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Data.Repository;
using Album.Plugin.MediaScan;
using Album.Plugin.Metadata;
using Aurena.Core;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Album.Plugin.Tracks;

/// <summary>
///     Contributes the <c>write-tags</c> node to the engine's registry at boot (§7). The factory resolves the
///     node's dependencies from the executor's per-workflow scope, so each run gets a fresh
///     <see cref="IAlbumRepository" /> for its read.
/// </summary>
internal sealed class WriteTagsNodeRegistration : IWorkflowNodeRegistration
{
    public void Register(IWorkflowNodeRegistry registry) =>
        registry.Register(
            WriteTagsNode.LogicalName,
            new WorkflowNodeDisplay(
                "Write tags",
                "Write the album's metadata into its audio files",
                "TagSimple"),
            sp => new WriteTagsNode(
                sp.GetRequiredService<IAlbumRepository>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<ISidecarService>(),
                sp.GetRequiredService<ISidecarTagWriter>(),
                sp.GetRequiredService<ILogger<WriteTagsNode>>()));
}
