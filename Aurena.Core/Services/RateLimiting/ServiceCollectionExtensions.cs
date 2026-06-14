// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aurena.Core.Services.RateLimiting;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Declares that calls keyed by <paramref name="key" /> should be spaced by at least
    ///     <paramref name="minInterval" />. Multiple registrations of the same key (e.g. from different
    ///     plugins hitting the same host) share one limiter at the most conservative interval.
    /// </summary>
    public static IServiceCollection AddRateLimiter(this IServiceCollection services, string key,
        TimeSpan minInterval)
    {
        return services.AddRateLimiter(new RateLimiterRegistration(key, minInterval));
    }

    /// <inheritdoc cref="AddRateLimiter(IServiceCollection,string,TimeSpan)" />
    public static IServiceCollection AddRateLimiter(this IServiceCollection services,
        RateLimiterRegistration registration)
    {
        services.TryAddSingleton<IRateLimiterRegistry, RateLimiterRegistry>();
        services.AddSingleton(registration);
        return services;
    }
}
