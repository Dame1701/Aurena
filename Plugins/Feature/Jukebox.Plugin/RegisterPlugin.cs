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
using Jukebox.Plugin.Data;
using Jukebox.Plugin.Jukebox;
using Jukebox.Plugin.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddDataServices();
        services.AddJukeboxServices();
        services.AddRemoteServices();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(JukeboxPluginViewModel), typeof(JukeboxNowPlayingView));
        globalDataTemplates.RegisterTemplate(typeof(JukeboxSettingsEditorViewModel), typeof(JukeboxSettingsEditorView));
    }
}