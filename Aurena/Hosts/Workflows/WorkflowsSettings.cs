// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
}

/// <summary>
///     Raised when the retention limit is edited. Domain, not integration: it is consumed inside the host (the
///     Workflows tab re-trims and reloads) and persisted by the generic <c>AddSettingsPersistence&lt;T&gt;</c>
///     subscriber, which per the event rules does not make it an integration contract.
/// </summary>
internal sealed record WorkflowsSettingsChangedEvent(int MaxRecent) : AppEvent, IDomainEvent;
