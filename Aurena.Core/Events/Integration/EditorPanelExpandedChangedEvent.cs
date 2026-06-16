// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record EditorPanelExpandedChangedEvent(bool IsExpanded) : AppEvent, IIntegrationEvent;