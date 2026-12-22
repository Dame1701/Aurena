// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure.Data;

// Primes the media-pool cache once the core schema is ready, so the synchronous ResolvePath/GetById
// reads (which run sync-over-async on first touch) always hit the lock-free fast path instead of
// blocking the caller on the lazy load. SchemaMigrationInitializer runs first (it's registered as the
// first hosted service), so the media_pools table exists by the time this starts.
internal sealed class MediaPoolServiceInitializer(IMediaPoolService mediaPoolService) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
        => mediaPoolService.GetAllAsync();

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}