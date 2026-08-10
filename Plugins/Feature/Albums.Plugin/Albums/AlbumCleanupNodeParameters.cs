// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Albums;

/// <summary>The cleanup node's template: the pool the album lives in, and its now-vacated old folder.</summary>
internal sealed record AlbumCleanupNodeParameters(MediaPoolId MediaPoolId, string OldDirRelative)
    : IWorkflowNodeParameters;