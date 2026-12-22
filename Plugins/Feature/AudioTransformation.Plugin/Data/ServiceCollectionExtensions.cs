// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Repository;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Data;

internal static class ServiceCollectionExtensions
{
    public static void AddDataServices(this IServiceCollection services)
    {
        services
            .AddDbContext<EncodingProfileContext>()
            .AddUnitOfWork<EncodingProfileContext>()
            .AddDatabaseMigrator<EncodingProfileContext>()
            .AddScoped<EncodingProfileRepository>();
    }
}