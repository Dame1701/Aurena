// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Remote;
using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using Jukebox.Plugin.Data;
using Jukebox.Plugin.MainView;
using Jukebox.Plugin.Remote;
using Jukebox.Plugin.Services;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddDbContext<JukeboxContext>()
            .AddSingleton<JukeboxService>()
            .AddSingleton<IJukeboxService>(sp => sp.GetRequiredService<JukeboxService>())
            .AddSingleton<IRemoteApiPlugin, JukeboxRemotePlugin>()
            .AddSingleton<JukeboxPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<JukeboxPluginViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(JukeboxPluginViewModel), typeof(JukeboxPluginView));
    }
}
