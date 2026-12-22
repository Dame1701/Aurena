// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     An <b>opaque</b> handle a workflow uses to name the resource it touches, so the engine can enforce
///     exclusivity without knowing any domain type (§6, §9). Each plugin maps its own typed id onto a key
///     (Album maps an <c>AlbumId</c> → key); the engine only ever compares keys for equality. Never parse a
///     key back into a domain id — it is deliberately just a string to the engine.
/// </summary>
public readonly record struct WorkflowResourceKey(string Value)
{
    public override string ToString() => Value;
}

/// <summary>How a workflow accesses a resource — the small admission vocabulary of §9.</summary>
public enum WorkflowResourceAccess
{
    /// <summary>
    ///     Safe to overlap: the default. Concurrent access is at worst a self-healing torn read, caught by the existing
    ///     optimistic version check.
    /// </summary>
    Shared,

    /// <summary>
    ///     Must be exclusive: only the rare operations (scan, relocation) that would create an unrecoverable hazard for a
    ///     concurrent job.
    /// </summary>
    Exclusive
}

/// <summary>
///     A workflow's claim on a resource: which resource, and with what access. V1 admission only needs the
///     <see cref="WorkflowResourceAccess.Exclusive" /> claims (scan, relocation) — everything else runs freely
///     as <see cref="WorkflowResourceAccess.Shared" /> — but the pair is the generic vocabulary the engine's
///     admission is expressed in (§9). The full per-resource reader/writer lock remains a future option.
/// </summary>
public readonly record struct WorkflowClaim(WorkflowResourceKey Key, WorkflowResourceAccess Access);