// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Marks a node whose work depends on something a restart destroys — a drive holding a disc, an open device,
///     a live connection — so an interrupted run of it must <b>not</b> be resumed automatically at launch
///     (docs/workflow-engine-plan.md §19). Recovery, finding such a node in flight, rolls that one node back and
///     marks the workflow <see cref="WorkflowOutcome.Faulted" /> instead of re-queueing it; nothing is admitted,
///     so nothing touches the hardware unbidden. The row's Retry then resumes at that node once the user has put
///     the world back.
///     <para>
///         Deliberately a <b>type-level marker</b> rather than a per-submission flag or a field on
///         <see cref="NodeIdentity" />: resumability is intrinsic to what a node does, so declaring it beside the
///         node means no caller can get it wrong (a per-submission flag rots the moment a second submit site
///         forgets it), and discovery can test for it without constructing the node — which carries its DI
///         collaborators.
///     </para>
///     <para>
///         Deliberately per <b>node</b>, not per workflow: recovery resumes at the node it stopped on, so the only
///         question that matters is whether <i>that</i> node can survive a restart. A rip chain interrupted during
///         encoding has every track already on disk and needs no disc at all — a workflow-level flag would throw
///         that away.
///     </para>
///     <para>
///         Most nodes need nothing here: they re-derive from durable state (files on disk, database rows) and
///         resume correctly by design. Mark a node only when resuming it would act on state a restart invalidates.
///     </para>
/// </summary>
public interface INonResumableAfterRestart;