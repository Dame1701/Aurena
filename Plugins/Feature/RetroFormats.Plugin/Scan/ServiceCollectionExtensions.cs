// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;

namespace RetroFormats.Plugin.Scan;

internal static class ServiceCollectionExtensions
{
    public static void AddScanServices(this IServiceCollection services)
    {
        services.AddSingleton<RetroScanService>();
    }
}