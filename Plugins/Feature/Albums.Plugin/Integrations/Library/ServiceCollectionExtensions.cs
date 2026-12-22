// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Microsoft.Extensions.DependencyInjection;

namespace Albums.Plugin.Integrations.Library;

internal static class ServiceCollectionExtensions
{
    public static void AddLibrarySource(this IServiceCollection services)
    {
        services.AddSingleton<ILibrarySource, AlbumLibrarySource>();
    }
}