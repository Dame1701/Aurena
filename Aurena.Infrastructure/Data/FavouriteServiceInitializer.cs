// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Microsoft.Extensions.Hosting;

namespace Aurena.Infrastructure.Data;

// Loads the favourite cache once the core schema is ready. SchemaMigrationInitializer runs first (it's
// registered as the first hosted service), so the favourites table exists by the time this starts.
internal sealed class FavouriteServiceInitializer(IFavouriteService favouriteService) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
        => favouriteService.LoadAsync();

    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}