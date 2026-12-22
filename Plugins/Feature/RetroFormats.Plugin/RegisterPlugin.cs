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
using RetroFormats.Plugin.Data;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Integrations.Library;
using RetroFormats.Plugin.Library;
using RetroFormats.Plugin.LoudnessAnalysis;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Scan;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;
using RetroFormats.Plugin.Workflow;

namespace RetroFormats.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddSettingsServices();
        services.AddDataServices();
        services.AddEngineServices();
        services.AddRegistryServices();
        services.AddScanServices();
        services.AddSearchServices();
        services.AddLibraryServices();
        services.AddLibrarySource();
        services.AddWorkflowServices();
        services.AddLoudnessAnalysisServices();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(RetroLibraryPluginViewModel), typeof(RetroLibraryView));
        globalDataTemplates.RegisterTemplate(typeof(RetroTrackListViewModel), typeof(RetroTrackListView));
        globalDataTemplates.RegisterTemplate(typeof(RetroSettingsEditorViewModel), typeof(RetroSettingsEditorView));
    }
}