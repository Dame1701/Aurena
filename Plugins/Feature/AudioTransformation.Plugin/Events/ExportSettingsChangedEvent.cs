// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;

namespace AudioTransformation.Plugin.Events;

// Published when an export is submitted, carrying the destination so it is remembered for next time. Domain,
// not integration: only this plugin's own generic settings-persistence subscriber consumes it (§Events).
internal record ExportSettingsChangedEvent(string LastDestinationFolder) : AppEvent, IDomainEvent;