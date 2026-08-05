// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Subsonic.Plugin.Events;

namespace Subsonic.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddSubsonicServer(this IServiceCollection services)
    {
        // Bind settings from appsettings.json and persist the plugin's own settings-changed event back to
        // the same section — the generic host persistence pipeline keeps the event a plugin-internal domain
        // event. The raw snapshot feeds the settings view-model; IOptions feeds the hosted service.
        services
            .AddPluginSettings<SubsonicSettings>(SubsonicSettings.SectionName)
            .AddSettingsPersistence<SubsonicServerSettingsChangedEvent>(SubsonicSettings.SectionName, (e, s) =>
            {
                s["Enabled"] = e.Enabled;
                s["Port"] = e.Port;
                s["Username"] = e.Username;
                s["Password"] = e.Password;
                s["ApiKey"] = e.ApiKey;
                s["StreamingProfileId"] = e.StreamingProfileId;
            });
        services.AddOptions<SubsonicSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
                configuration.GetSection(SubsonicSettings.SectionName).Bind(settings));

        services.AddSingleton<SubsonicHostedService>();
        services.AddHostedService(sp => sp.GetRequiredService<SubsonicHostedService>());

        services.AddSingleton<SubsonicSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<SubsonicSettingsViewModel>());
    }
}