// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     The Workflows tab's persisted settings.
/// </summary>
internal sealed class WorkflowsSettings
{
    public const string SectionName = "Workflows";

    /// <summary>Below this a single rip would push its own history off the list before it could be read.</summary>
    public const int MinimumRecent = 5;

    /// <summary>
    ///     A guard rail, not a judgement: the tab rebuilds every row's node diagram from these records, so an
    ///     unbounded value would make opening the tab progressively slower.
    /// </summary>
    public const int MaximumRecent = 500;

    public const int DefaultMaxRecent = 30;

    /// <summary>
    ///     How many finished workflows to keep. This is a <b>retention</b> limit, not just a display one — what
    ///     falls off the end is deleted from the database, so the list on screen is the whole history rather
    ///     than a window onto a pile that grows forever behind it.
    /// </summary>
    public int MaxRecent { get; set; } = DefaultMaxRecent;

    /// <summary>
    ///     How the node cards are sized in a workflow's diagram: <c>true</c> stretches them to fill the row
    ///     (the connectors absorb the slack), <c>false</c> gives each a fixed width and lets a long chain
    ///     scroll. Toggled from the tab's footer and persisted, so the choice survives a restart.
    /// </summary>
    public bool NodesFillRow { get; set; } = true;
}

/// <summary>
///     Raised when the retention limit is edited. Domain, not integration: it is consumed inside the host (the
///     Workflows tab re-trims and reloads) and persisted by the generic <c>AddSettingsPersistence&lt;T&gt;</c>
///     subscriber, which per the event rules does not make it an integration contract.
/// </summary>
internal sealed record WorkflowsSettingsChangedEvent(int MaxRecent) : AppEvent, IDomainEvent;

/// <summary>
///     Raised when the node-sizing toggle in the tab's footer flips. Domain, not integration: it is a
///     host-internal display preference, persisted by the generic <c>AddSettingsPersistence&lt;T&gt;</c>
///     subscriber into the same section as the retention limit.
/// </summary>
internal sealed record WorkflowsDisplaySettingsChangedEvent(bool NodesFillRow) : AppEvent, IDomainEvent;