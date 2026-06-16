// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Enums;

namespace Aurena.Core.Events;

public sealed record AppModeChangedEvent(AppMode Mode) : AppEvent, IIntegrationEvent;