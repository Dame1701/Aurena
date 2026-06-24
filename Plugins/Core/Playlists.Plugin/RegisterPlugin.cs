// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
