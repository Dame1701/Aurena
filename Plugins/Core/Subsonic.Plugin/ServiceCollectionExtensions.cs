// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using Aurena.UI.Editors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Subsonic.Plugin;

internal static class ServiceCollectionExtensions
{
    public static void AddSubsonicServer(this IServiceCollection services)
    {
        // The host registers IConfiguration as a singleton, so settings bind lazily from the container
        // rather than needing configuration handed in at registration time. The raw snapshot feeds the
        // settings view-model; IOptions feeds the hosted service.
        services.AddSingleton(sp =>
            sp.GetRequiredService<IConfiguration>()
                .GetSection(SubsonicSettings.SectionName)
                .Get<SubsonicSettings>() ?? new SubsonicSettings());
        services.AddOptions<SubsonicSettings>()
            .Configure<IConfiguration>((settings, configuration) =>
                configuration.GetSection(SubsonicSettings.SectionName).Bind(settings));

        services.AddSingleton<SubsonicHostedService>();
        services.AddHostedService(sp => sp.GetRequiredService<SubsonicHostedService>());

        services.AddSingleton<SubsonicSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<SubsonicSettingsViewModel>());
    }
}
