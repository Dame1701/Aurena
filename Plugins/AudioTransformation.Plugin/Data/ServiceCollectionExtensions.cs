// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
            .AddDatabaseMigrator<EncodingProfileContext>(EncodingProfileMigrationsHistory.RenameLegacyTableAsync)
            .AddScoped<EncodingProfileRepository>();
    }
}
