// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Album.Plugin.Tracks;

/// <summary>
///     Template for the <c>write-tags</c> node (§7): just the album id. The rich inputs — the track file list
///     and each file's sidecar — are re-derived from the (already-committed) album at run time, which is what
///     keeps the node's <c>Start</c> idempotent and its persisted parameters tiny.
///     <para>
///         It lives here, <c>internal</c> and beside its node (§17.2 R1). A producing workflow in another plugin
///         appends write-tags as one of its completion steps, but obtains the built definition from
///         <c>IAlbumIngestionContributor</c> rather than constructing this type.
///     </para>
/// </summary>
internal sealed record WriteTagsNodeParameters(AlbumId AlbumId) : IWorkflowNodeParameters
{
    /// <summary>The logical name this plugin registers the write-tags node under.</summary>
    public const string NodeName = "write-tags";
}
