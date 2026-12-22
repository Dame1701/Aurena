// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The copy node's payload for a submitter that already knows its file list — the mappings travel in the
///     payload instead of being re-derived when the node runs. Public and here because the submitter builds it
///     (collection export, §12.6) while the provider that consumes it lives in the engine.
/// </summary>
public sealed record ExplicitFileMappingPayload(ImmutableArray<WorkflowFileMapping> Files)
{
    /// <summary>The descriptor key <see cref="FileCopyNodeParameters.DescriptorKey" /> must name for this payload.</summary>
    public const string DescriptorKey = "explicit-mappings";
}