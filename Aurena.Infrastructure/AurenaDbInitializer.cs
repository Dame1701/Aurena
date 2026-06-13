// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure;

public class AurenaDbInitializer : IHostedService
{
    private readonly ILogger<AurenaDbInitializer> _logger;
    private readonly IRatingService _ratingService;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public AurenaDbInitializer(
        IServiceScopeFactory serviceScopeFactory,
        IRatingService ratingService,
        ILogger<AurenaDbInitializer> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _ratingService = ratingService;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Applying core database migrations");
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AurenaContext>();
        await context.Database.MigrateAsync(cancellationToken);
        _logger.LogInformation("Core database migrations complete");
        await _ratingService.LoadAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}