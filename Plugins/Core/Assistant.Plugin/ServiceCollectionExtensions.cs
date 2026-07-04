// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Assistant.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddAssistant(this IServiceCollection services)
    {
        // Registered once and exposed as the hosted service so the host's lifetime starts/stops the
        // in-process MCP server alongside the app (mirrors RemoteWeb.Plugin's RemoteWebService).
        services.AddSingleton<AssistantMcpService>();
        services.AddHostedService(sp => sp.GetRequiredService<AssistantMcpService>());

        // The agent loop behind the host's mini-player prompt. Registering IAssistantAgent is what makes
        // the mini player show its AI lane; drop this plugin and the mini player is transport-only.
        services.AddSingleton<Aurena.Core.IAssistantAgent, AssistantAgentService>();
    }
}
