// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Assistant.Plugin.Diagnostics;
using Assistant.Plugin.Events;
using Aurena.Core;
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace Assistant.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddAssistant(this IServiceCollection services)
    {
        // User-tunable settings, bound from appsettings.json and persisted back whenever the settings editor
        // publishes AssistantSettingsChangedEvent. The singleton is shared into the MCP child container so the
        // discovery tools read the current track limit live.
        services
            .AddPluginSettings<AssistantSettings>(AssistantSettings.SectionName)
            .AddSettingsPersistence<AssistantSettingsChangedEvent>(AssistantSettings.SectionName, (e, s) =>
            {
                s["Enabled"] = e.Enabled;
                s["Endpoint"] = e.Endpoint;
                s["Model"] = e.Model;
                s["TrackLimit"] = e.TrackLimit;
                s["HistoryTurns"] = e.HistoryTurns;
            });

        // Captures the real detail of a tool exception the MCP SDK would otherwise swallow behind "An error
        // occurred". A single shared instance: the server writes to it (via its capturing log provider), the
        // agent loop reads from it to enrich the result the mini player shows.
        services.AddSingleton<ToolInvocationErrorSink>();

        // Registered once and exposed as the hosted service so the host's lifetime starts/stops the
        // in-process MCP server alongside the app (mirrors RemoteWeb.Plugin's RemoteWebService).
        services.AddSingleton<AssistantMcpService>();
        services.AddHostedService(sp => sp.GetRequiredService<AssistantMcpService>());

        // The agent loop behind the host's mini-player prompt. Registering IAssistantAgent is what makes
        // the mini player show its AI lane; drop this plugin and the mini player is transport-only.
        services.AddSingleton<IAssistantAgent, AssistantAgentService>();

        // The "Assistant (MCP)" section in the shared Settings editor.
        services.AddSingleton<AssistantSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<AssistantSettingsViewModel>());
    }
}