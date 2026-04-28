// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tagger.Plugin.Data;

namespace Tagger.Plugin.Services;

internal sealed class TaggerHostedService(
    IServiceScopeFactory serviceScopeFactory,
    ILogger<TaggerHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Applying tagger database migrations");
        using var scope = serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<TaggerContext>();
        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Tagger database migrations complete");
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
