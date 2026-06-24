// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace Album.Plugin.Events;

internal sealed record MediaScanSettingsChangedEvent(
    string ApiKey,
    double MinimumConfidence) : AppEvent, IDomainEvent;