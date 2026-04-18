// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Remote;

public static class ServiceCollectionExtensions
{
    public static void AddRemoteApi(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration
            .GetSection(RemoteApiSettings.SectionName)
            .Get<RemoteApiSettings>() ?? new RemoteApiSettings();

        services.AddSingleton(settings);
        services.AddSingleton<RemoteApiService>();
        services.AddHostedService(sp => sp.GetRequiredService<RemoteApiService>());
    }
}
