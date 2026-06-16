// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Events;

public sealed record RequestPluginTabChangeEvent(string PluginName) : AppEvent, IIntegrationEvent, IAppCommand;