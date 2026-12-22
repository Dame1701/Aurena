// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;

namespace Albums.Plugin.Albums;

/// <summary>The cleanup node's template: the pool the album lives in, and its now-vacated old folder.</summary>
internal sealed record AlbumCleanupNodeParameters(MediaPoolId MediaPoolId, string OldDirRelative)
    : IWorkflowNodeParameters;