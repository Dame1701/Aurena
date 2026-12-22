// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     The seam the engine uses to move a node's typed template across the opaque parameter boundary, without
///     the engine ever knowing the concrete template type. Implemented for you by
///     <see cref="WorkflowNode{TParameters}" /> — node authors never implement this by hand. The engine binds
///     the persisted JSON before it calls <see cref="IWorkflowNode.StartAsync" /> (on first run and on every
///     retry/recovery).
/// </summary>
public interface IParameterisedWorkflowNode
{
    /// <summary>Rehydrate this node's typed template from its persisted JSON (<c>Wf_Node.ParametersJson</c>).</summary>
    void BindParameters(string parametersJson);
}