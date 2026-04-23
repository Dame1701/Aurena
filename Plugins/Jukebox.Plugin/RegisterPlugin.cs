// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Remote;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Jukebox.Plugin.Configuration;
using Jukebox.Plugin.Data;
using Jukebox.Plugin.Editors;
using Jukebox.Plugin.NowPlaying;
using Jukebox.Plugin.Remote;
using Jukebox.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddSingleton(_ => JukeboxSettings.Load())
            .AddDbContext<JukeboxContext>()
            .AddSingleton<JukeboxService>()
            .AddSingleton<IJukeboxService>(sp => sp.GetRequiredService<JukeboxService>())
            .AddSingleton<IRemoteApiPlugin, JukeboxRemotePlugin>()
            .AddSingleton<JukeboxNowPlayingViewModel>()
            .AddSingleton<IJukeboxNowPlayingViewModel>(sp => sp.GetRequiredService<JukeboxNowPlayingViewModel>())
            .AddSingleton<JukeboxSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<JukeboxSettingsEditorViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(JukeboxNowPlayingViewModel), typeof(JukeboxNowPlayingView));
        globalDataTemplates.RegisterTemplate(typeof(JukeboxSettingsEditorViewModel), typeof(JukeboxSettingsEditorView));
    }
}