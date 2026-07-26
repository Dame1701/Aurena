// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The generic file-copy node's typed template (§7): which <see cref="IFileCollectionDescriptorProvider" />
///     to use, and the opaque payload that provider needs to build the descriptor at run time. Both are small
///     serialisable strings — the rich file list is re-derived by the descriptor at execution, which is what
///     keeps the node's <c>Start</c> idempotent. Public and here in the abstractions because a plugin builds
///     one when it submits a relocation/copy workflow (§6), even though the node itself lives in the engine.
/// </summary>
/// <param name="DescriptorKey">Names the <see cref="IFileCollectionDescriptorProvider" /> (e.g. "album-relocate").</param>
/// <param name="PayloadJson">The provider-defined JSON the descriptor is built from (e.g. album id + target dir).</param>
/// <param name="ResumableCopyThreshold">
///     Overrides <see cref="WorkflowEngineOptions.ResumableCopyThreshold" /> for this copy: files at or above it
///     use the resumable streamed path, below it the fast whole-file copy. Set 0 to always stream (e.g. copying
///     to a network destination); leave null to use the engine default. Per-copy so a local relocation keeps the
///     fast path while a network export streams.
/// </param>
public sealed record FileCopyNodeParameters(
    string DescriptorKey,
    string PayloadJson,
    long? ResumableCopyThreshold = null) : IWorkflowNodeParameters
{
    /// <summary>The logical name the engine registers the generic copy node under.</summary>
    public const string NodeName = "file-copy";
}
