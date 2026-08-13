// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace Scrobbling.Plugin.Scrobbling;

internal static class ScrobbleHttpClient
{
    public const string Name = "scrobbling";

    private const string UserAgent = "Aurena/1.0 (+https://github.com/aurena)";

    public static IServiceCollection AddScrobbleHttpClient(this IServiceCollection services)
    {
        services.AddHttpClient(Name, client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }
}
