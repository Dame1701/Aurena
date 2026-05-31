// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Audora.Infrastructure;

public class AudoraDbInitializer : IHostedService
{
    private readonly ILogger<AudoraDbInitializer> _logger;
    private readonly IRatingService _ratingService;
    private readonly IServiceScopeFactory _serviceScopeFactory;

    public AudoraDbInitializer(
        IServiceScopeFactory serviceScopeFactory,
        IRatingService ratingService,
        ILogger<AudoraDbInitializer> logger)
    {
        _serviceScopeFactory = serviceScopeFactory;
        _ratingService = ratingService;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Applying core database migrations");
        using var scope = _serviceScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AudoraContext>();
        await context.Database.MigrateAsync(cancellationToken);
        _logger.LogInformation("Core database migrations complete");
        await _ratingService.LoadAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}