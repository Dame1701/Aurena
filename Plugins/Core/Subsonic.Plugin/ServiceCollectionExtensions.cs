// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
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
        // event. The raw snapshot feeds the settings view-model; IOptions feeds the hosted service. Both are
        // hydrated with the password/API key from the OS credential store, where those secrets now live.
        services
            .AddPluginSettings<SubsonicSettings>(SubsonicSettings.SectionName, (s, store) =>
            {
                s.Password = store.Get(SubsonicSecretKeys.Password) ?? s.Password;
                s.ApiKey = store.Get(SubsonicSecretKeys.ApiKey) ?? s.ApiKey;
            })
            .AddSettingsPersistence<SubsonicServerSettingsChangedEvent>(SubsonicSettings.SectionName, (e, s) =>
            {
                // Password/ApiKey are secrets → OS credential store (AddSecretPersistence below), not JSON.
                // Removed, not just skipped: builds before the credential store wrote them here in
                // plaintext, and the section is mutated in place, so skipping would preserve them for good.
                s.Remove("Password");
                s.Remove("ApiKey");
                s["Enabled"] = e.Enabled;
                s["Port"] = e.Port;
                s["Username"] = e.Username;
                s["StreamingProfileId"] = e.StreamingProfileId;
            })
            .AddSecretPersistence<SubsonicServerSettingsChangedEvent>(e =>
                [(SubsonicSecretKeys.Password, e.Password), (SubsonicSecretKeys.ApiKey, e.ApiKey)]);

        services.AddOptions<SubsonicSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
                configuration.GetSection(SubsonicSettings.SectionName).Bind(settings))
            .PostConfigure<ISecretStore>((settings, store) =>
            {
                settings.Password = store.Get(SubsonicSecretKeys.Password) ?? settings.Password;
                settings.ApiKey = store.Get(SubsonicSecretKeys.ApiKey) ?? settings.ApiKey;
            });

        services.AddSingleton<SubsonicHostedService>();
        services.AddHostedService(sp => sp.GetRequiredService<SubsonicHostedService>());

        services.AddSingleton<SubsonicSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<SubsonicSettingsViewModel>());
    }
}