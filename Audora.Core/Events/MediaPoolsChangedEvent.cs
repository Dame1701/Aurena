// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Events;

// Raised whenever the set of media pools changes (added, updated, deleted, or the
// default reassigned). Lets UI that gates on pool availability re-evaluate live.
[MessagePackObject(true)]
public sealed record MediaPoolsChangedEvent : AppEvent;
