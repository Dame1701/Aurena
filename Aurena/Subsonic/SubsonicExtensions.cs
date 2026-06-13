// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Subsonic;

public static class SubsonicExtensions
{
    public static IServiceCollection AddSubsonicServer(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<SubsonicSettings>(
            configuration.GetSection(SubsonicSettings.SectionName));

        services.AddSingleton<SubsonicHostedService>();
        services.AddHostedService<SubsonicHostedService>(sp => sp.GetRequiredService<SubsonicHostedService>());

        return services;
    }
}