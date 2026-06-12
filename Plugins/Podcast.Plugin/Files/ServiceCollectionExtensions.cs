// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace Podcast.Plugin.Files;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddFileServices(this IServiceCollection services)
    {
        return services.AddSingleton<IFileCopyService, FileCopyService>();
    }
}