// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace RetroFormats.Plugin.Events;

internal sealed record RetroLibraryLoadedEvent : AppEvent, IDomainEvent;
