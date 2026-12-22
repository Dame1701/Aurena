// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Assistant.Plugin;

// Stands up an in-process MCP server so an MCP client — the MCP Inspector, Claude Code, or the local-LLM
// prompt app behind the mini player — can drive Aurena's existing services as tools, and contributes its
// own section to the Settings editor. Kept a Core plugin so the whole AI/MCP experiment is cleanly
// removable: drop the plugin folder and the host is unchanged.
[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddAssistant();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(
            typeof(AssistantSettingsViewModel), typeof(AssistantSettingsView));
    }
}