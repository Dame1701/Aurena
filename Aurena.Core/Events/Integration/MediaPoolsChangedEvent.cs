// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

// Raised whenever the set of media pools changes (added, updated, deleted, or the
// default reassigned). Lets UI that gates on pool availability re-evaluate live.
public sealed record MediaPoolsChangedEvent : AppEvent, IIntegrationEvent;