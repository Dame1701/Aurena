// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Data.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AudioTransformation.Plugin.CdRipper;

internal sealed class RipperHostedService(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<RipperHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Applying ripper database migrations");
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<EncodingProfileContext>();
        await EncodingProfileMigrationsHistory.RenameLegacyTableAsync(context, cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Ripper database migrations complete");
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}