// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Services;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;
using RemoteWeb.Plugin.Events;

namespace RemoteWeb.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddRemoteWeb(this IServiceCollection services)
    {
        // Bind settings from appsettings.json and persist the plugin's own settings-changed event back to
        // the same section — the generic host persistence pipeline keeps the event a plugin-internal domain
        // event (no concrete subscriber in the host).
        services
            .AddPluginSettings<RemoteWebSettings>(RemoteWebSettings.SectionName)
            .AddSettingsPersistence<RemoteWebSettingsChangedEvent>(RemoteWebSettings.SectionName, (e, s) =>
            {
                s["Enabled"] = e.Enabled;
                s["Port"] = e.Port;
                s["HttpsEnabled"] = e.HttpsEnabled;
                if (e.CertificatePath is not null)
                {
                    s["CertificatePath"] = e.CertificatePath;
                }
                else
                {
                    s.Remove("CertificatePath");
                }

                if (e.CertificatePassword is not null)
                {
                    s["CertificatePassword"] = e.CertificatePassword;
                }
                else
                {
                    s.Remove("CertificatePassword");
                }
            });

        services.AddSingleton<RemoteWebService>();
        services.AddHostedService(sp => sp.GetRequiredService<RemoteWebService>());

        services.AddSingleton<RemoteWebSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<RemoteWebSettingsViewModel>());
    }
}