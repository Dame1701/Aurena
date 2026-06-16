// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;

namespace Aurena.Core.Events;

public sealed record CancelLibraryScanEvent(MediaLibraryId Id) : AppEvent, IIntegrationEvent, IAppCommand;