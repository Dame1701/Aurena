// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Albums;

/// <summary>The pointer-flip node's template: which album, and the pool-relative folder its files now live in.</summary>
internal sealed record AlbumPointerFlipNodeParameters(AlbumId AlbumId, string TargetDirRelative)
    : IWorkflowNodeParameters;