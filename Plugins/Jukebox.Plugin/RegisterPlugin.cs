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
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.UI.Editors;
using Jukebox.Plugin.UI.NowPlaying;
using Jukebox.Plugin.Remote;
using Jukebox.Plugin.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddSingleton(sp => sp.GetRequiredService<IConfiguration>()
                .GetSection(JukeboxSettings.SectionName).Get<JukeboxSettings>() ?? new JukeboxSettings())
            .AddDbContext<JukeboxContext>()
            .AddSingleton<JukeboxService>()
            .AddSingleton<IJukeboxService>(sp => sp.GetRequiredService<JukeboxService>())
            .AddSingleton<IRemoteApiPlugin, JukeboxRemotePlugin>()
            .AddSingleton<JukeboxPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<JukeboxPluginViewModel>())
            .AddSingleton<JukeboxSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<JukeboxSettingsEditorViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(JukeboxPluginViewModel), typeof(JukeboxNowPlayingView));
        globalDataTemplates.RegisterTemplate(typeof(JukeboxSettingsEditorViewModel), typeof(JukeboxSettingsEditorView));
    }
}