// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Aurena.Data;

// Turnkey first-run bootstrap: when the deployment declares a default media-pool root
// (config key MediaPools:DefaultRootPath) and no pools exist yet, create it as the default
// pool. This makes the downloadable Pi 5 image boot straight into a usable library pointing
// at /srv/aurena/music with no manual MediaPools step. The key is empty on desktop builds,
// so this is a no-op there. Seeding only when there are zero pools keeps it idempotent — it
// never re-adds or clobbers the user's pools on later boots. Runs after the schema is ready
// (registered after SchemaMigrationInitializer).
internal sealed class DefaultMediaPoolSeeder(
    IMediaPoolService mediaPoolService,
    IConfiguration configuration) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var rootPath = configuration["MediaPools:DefaultRootPath"];
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return;
        }

        var pools = await mediaPoolService.GetAllAsync().ConfigureAwait(false);
        if (pools.Count > 0)
        {
            return;
        }

        await mediaPoolService.AddAsync("Music", rootPath, isDefault: true).ConfigureAwait(false);
    }

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
