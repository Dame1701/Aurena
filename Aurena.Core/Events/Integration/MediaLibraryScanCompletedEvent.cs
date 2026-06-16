// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record MediaLibraryScanCompletedEvent(MediaLibraryId Id) : AppEvent, IIntegrationEvent;