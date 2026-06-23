// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------


namespace Aurena.Core.Events;

/// <summary>
///     Published by any subscriber that wants to know which media tab is currently in front.
///     MediaPluginsHostViewModel responds by re-publishing a SelectedPluginChangedEvent.
/// </summary>
public sealed record SelectedPluginRequestedEvent : AppEvent, IIntegrationEvent, IAppCommand;
