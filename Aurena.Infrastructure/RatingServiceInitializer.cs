// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure;

// Loads the rating cache once the core schema is ready. SchemaMigrationInitializer runs first (it's
// registered as the first hosted service), so the ratings table exists by the time this starts.
internal sealed class RatingServiceInitializer(IRatingService ratingService) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        return ratingService.LoadAsync();
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
