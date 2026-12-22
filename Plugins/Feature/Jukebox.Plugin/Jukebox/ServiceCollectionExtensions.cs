// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Jukebox.Plugin.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Jukebox;

internal static class ServiceCollectionExtensions
{
    public static void AddJukeboxServices(this IServiceCollection services)
    {
        services
            .AddPluginSettings<JukeboxSettings>(JukeboxSettings.SectionName)
            .AddSettingsPersistence<JukeboxSettingsChangedEvent>(JukeboxSettings.SectionName, (e, s) =>
            {
                s["CooldownEnabled"] = e.CooldownEnabled;
                s["CooldownDurationSeconds"] = e.CooldownDurationSeconds;
            })
            .AddSingleton<JukeboxService>()
            .AddSingleton<IJukeboxService>(sp => sp.GetRequiredService<JukeboxService>())
            .AddHostedService(sp => sp.GetRequiredService<JukeboxService>())
            .AddSingleton<JukeboxPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<JukeboxPluginViewModel>())
            .AddSingleton<JukeboxSettingsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<JukeboxSettingsEditorViewModel>());
    }
}