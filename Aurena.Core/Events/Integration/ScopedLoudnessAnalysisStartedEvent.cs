// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

/// <summary>
///     A collection-scoped deep-loudness run has begun — the opening half of
///     <see cref="ScopedLoudnessAnalysisCompletedEvent" />, published by the engine's scope-scoped loudness node
///     as it starts. It names which collection (the same opaque source/scope pair the node was given) <b>and</b>
///     the workflow carrying it, which is what lets a detail view follow that one run's progress: the engine's
///     status stream identifies workflows by id and knows nothing of collections, so without this a view could
///     only guess from the workflow's display name.
///     <para>
///         Announced by the node itself rather than by whoever submitted it, so a view picks up a run it did not
///         start — one launched from a grid tile before the collection was opened, or recovered after a restart.
///     </para>
/// </summary>
public sealed record ScopedLoudnessAnalysisStartedEvent(SourceId SourceId, string ScopeKey, WorkflowId WorkflowId)
    : AppEvent, IIntegrationEvent;