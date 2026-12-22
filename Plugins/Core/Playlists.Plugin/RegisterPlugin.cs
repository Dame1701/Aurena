// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Playlists.Plugin;

// The loader-discovered entry point. Playlists used to be linked straight into the host (the host called
// AddPlaylists()); it is now a Core plugin the PluginManager finds and registers like any other, so
// dropping its DLL removes playlists + smart playlists (and their settings/editor) and the app still runs.
[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddPlaylists();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterPlaylistTemplates();
    }
}