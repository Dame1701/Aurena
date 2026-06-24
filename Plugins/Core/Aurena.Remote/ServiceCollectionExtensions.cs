// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using Aurena.UI.Editors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Remote;

internal static class ServiceCollectionExtensions
{
    public static void AddRemoteApi(this IServiceCollection services)
    {
        // The host registers IConfiguration as a singleton, so settings bind lazily from the container
        // rather than needing configuration handed in at registration time.
        services.AddSingleton(sp =>
            sp.GetRequiredService<IConfiguration>()
                .GetSection(RemoteApiSettings.SectionName)
                .Get<RemoteApiSettings>() ?? new RemoteApiSettings());

        services.AddSingleton<RemoteApiService>();
        services.AddHostedService(sp => sp.GetRequiredService<RemoteApiService>());

        services.AddSingleton<RemoteApiSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<RemoteApiSettingsViewModel>());
    }
}
