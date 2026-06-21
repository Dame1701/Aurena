// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Services;
using Aurena.Remote;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Events;
using Jukebox.Plugin.Jukebox;
using Jukebox.Plugin.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services
            .AddPluginSettings<JukeboxSettings>(JukeboxSettings.SectionName)
            .AddSettingsPersistence<JukeboxSettingsChangedEvent>(JukeboxSettings.SectionName, (e, s) =>
            {
                s["CooldownEnabled"] = e.CooldownEnabled;
                s["CooldownDurationSeconds"] = e.CooldownDurationSeconds;
            })
            .AddDbContext<JukeboxContext>()
            .AddScoped<IJukeboxRepository, JukeboxRepository>()
            .AddUnitOfWork<JukeboxContext>()
            .AddDatabaseMigrator<JukeboxContext>()
            .AddSingleton<JukeboxService>()
            .AddSingleton<IJukeboxService>(sp => sp.GetRequiredService<JukeboxService>())
            .AddHostedService(sp => sp.GetRequiredService<JukeboxService>())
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