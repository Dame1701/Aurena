// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Album.Plugin.Albums;

/// <summary>
///     Template for the <c>album-finalise</c> node: the folder a producing workflow has just filled. Pairs with
///     <see cref="AlbumDbStoreNodeParameters" /> — the same pool and pool-relative directory that node claimed —
///     and lives here for the same reason: it belongs with its node (§17.2 R1), and producers obtain it through
///     <c>IAlbumIngestionContributor</c> rather than constructing it.
/// </summary>
internal sealed record AlbumFinaliseNodeParameters(MediaPoolId MediaPoolId, string DirectoryPath)
    : IWorkflowNodeParameters
{
    /// <summary>The logical name this plugin registers the finalise node under.</summary>
    public const string NodeName = "album-finalise";
}
