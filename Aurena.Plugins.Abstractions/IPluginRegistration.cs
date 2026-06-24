// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Plugins.Abstractions;

// The host-facing contract every plugin implements: contribute the plugin's services into the shared
// container. Deliberately free of any UI dependency so a headless host can load service-only plugins.
// A plugin that also contributes views implements IPluginViewRegistration (in Aurena.UI) alongside this.
public interface IPluginRegistration
{
    void RegisterServices(IServiceCollection services);
}
