// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Infrastructure.Services;
using Audora.Remote;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Jukebox;
using Jukebox.Plugin.Remote;
using Jukebox.Plugin.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddSingleton<ISettingsPersistenceContributor, JukeboxPluginSettingsContributor>()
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