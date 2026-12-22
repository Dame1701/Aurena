// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Handed to each node's <see cref="IWorkflowNode.StartAsync" />. Carries the workflow identity and the
///     advisory-progress sink. (There is no inter-node blackboard: every node's inputs come from its typed
///     template, built with all values known at submission — §7, §12 — so there is no runtime hand-off to
///     carry. Reintroduce one only if a node genuinely needs a value produced by a prior node at run time.)
/// </summary>
public interface IWorkflowNodeContext
{
    /// <summary>The workflow this node is running in.</summary>
    WorkflowId WorkflowId { get; }

    /// <summary>
    ///     Push an advisory progress update. The engine coalesces these and republishes them for the UI (§12.5);
    ///     they are never persisted. Safe to call frequently — the engine throttles.
    /// </summary>
    void ReportProgress(WorkflowNodeProgress progress);
}