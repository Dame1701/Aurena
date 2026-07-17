// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record AccentColourChangedEvent(string AccentHex) : AppEvent, IIntegrationEvent;