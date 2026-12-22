// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure.Data;

// Loads the loudness cache once the core schema is ready. SchemaMigrationInitializer runs first (it's
// registered as the first hosted service), so the loudness table exists by the time this starts.
internal sealed class LoudnessServiceInitializer(ILoudnessService loudnessService) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
        => loudnessService.LoadAsync();

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}