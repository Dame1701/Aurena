// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Registry;

internal static class ServiceCollectionExtensions
{
    public static void AddRegistryServices(this IServiceCollection services)
    {
        services.AddSingleton<RetroAgentRegistry>();
    }
}