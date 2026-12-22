// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

/// <summary>
///     Published by the workflow engine whenever a workflow's state changes — submitted, admitted, a node
///     advances, an advisory progress tick, or it reaches a terminal state (docs/workflow-engine-plan.md §12.5).
///     A notification (no <c>IAppCommand</c> marker): it reports a fact. Integration, because a concrete
///     cross-assembly subscriber (the host's Workflows tab) consumes it — hence <c>public</c> and here in
///     <c>Aurena.Core/Events/Integration/</c>. The tab upserts a row per <see cref="WorkflowStatusSnapshot.Id" />.
/// </summary>
public sealed record WorkflowStatusChangedEvent(WorkflowStatusSnapshot Status) : AppEvent, IIntegrationEvent;