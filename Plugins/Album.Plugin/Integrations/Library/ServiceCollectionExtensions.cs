// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Integrations.Library;

internal static class ServiceCollectionExtensions
{
    public static void AddLibrarySource(this IServiceCollection services)
    {
        services.AddSingleton<ILibrarySource, AlbumLibrarySource>();
    }
}