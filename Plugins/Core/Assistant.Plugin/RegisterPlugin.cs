// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Plugins.Abstractions;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Assistant.Plugin;

// Service-only plugin (no Avalonia view yet): it stands up an in-process MCP server so an external
// MCP client — the MCP Inspector, Claude Code, or later the local-LLM prompt app — can drive Aurena's
// existing services as tools. Kept a Core plugin so the whole AI/MCP experiment is cleanly removable:
// drop the plugin folder and the host is unchanged.
[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddAssistant();
    }
}
