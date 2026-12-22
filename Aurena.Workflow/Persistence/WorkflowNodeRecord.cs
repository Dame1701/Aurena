// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Workflow.Persistence;

/// <summary>
///     One node in a workflow: its persisted <b>definition</b> (logical name + parameters) co-located with its
///     <b>status</b> (state + attempt count). The definition half is what §11/§35 call "logical node names +
///     their parameters" — resolved back to an <see cref="Abstractions.IWorkflowNode" /> through the registry,
///     never deserialised from a type blob, so a renamed/removed node degrades to a graceful Faulted.
///     <para>
///         <see cref="ParametersJson" /> holds only small, serialisable primitives/ids (an AlbumId, a target
///         path) — never a domain object graph. The node re-derives its rich inputs (e.g. an
///         <see cref="Abstractions.IFileCollectionDescriptor" />) from these at run time, which is exactly what
///         makes idempotent replay possible.
///     </para>
/// </summary>
internal sealed class WorkflowNodeRecord
{
    /// <summary>Owning workflow (composite key part 1).</summary>
    public WorkflowId WorkflowId { get; set; }

    /// <summary>Position in the linear sequence (composite key part 2); execution order.</summary>
    public int NodeIndex { get; set; }

    /// <summary>The registry key the node is resolved by ("file-copy", "album-store", …).</summary>
    public string LogicalName { get; set; } = string.Empty;

    /// <summary>Small primitive parameters as JSON (an object of string values). Never a serialised graph.</summary>
    public string ParametersJson { get; set; } = "{}";

    public WorkflowNodeState State { get; set; } = WorkflowNodeState.Pending;

    /// <summary>How many times this node has been started; compared against the retry ceiling.</summary>
    public int AttemptCount { get; set; }
}