// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

public sealed record CrossfadeSettingsChangedEvent(bool Enabled, int DurationSeconds) : AppEvent, IIntegrationEvent;