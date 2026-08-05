// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Core.Events;

public sealed record RequestPluginTabChangeEvent(string PluginName) : AppEvent, IIntegrationEvent, IAppCommand;