// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.Configuration;
using NSubstitute;

namespace Aurena.Tests.Infrastructure;

// DefaultMediaPoolSeeder is the turnkey first-run bootstrap for the downloadable image: it creates a
// default pool from MediaPools:DefaultRootPath only when the key is set AND no pools exist yet. These
// tests pin all three branches so it stays a no-op on desktop (empty key) and never clobbers existing pools.
public sealed class DefaultMediaPoolSeederTests
{
    private readonly IMediaPoolService _mediaPoolService = Substitute.For<IMediaPoolService>();

    [Fact]
    public async Task Seeds_default_pool_when_path_configured_and_no_pools_exist()
    {
        _mediaPoolService.GetAllAsync().Returns(Array.Empty<MediaPool>());
        var seeder = CreateSeeder("/srv/aurena/music");

        await seeder.StartAsync(CancellationToken.None);

        await _mediaPoolService.Received(1).AddAsync("Music", "/srv/aurena/music", true);
    }

    [Fact]
    public async Task Does_nothing_when_path_not_configured()
    {
        var seeder = CreateSeeder(defaultRootPath: null);

        await seeder.StartAsync(CancellationToken.None);

        await _mediaPoolService.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, default);
        await _mediaPoolService.DidNotReceive().GetAllAsync();
    }

    [Fact]
    public async Task Does_nothing_when_pools_already_exist()
    {
        _mediaPoolService.GetAllAsync().Returns(new[]
        {
            new MediaPool
            {
                Name = "Existing",
                RootPath = "/music",
                IsDefault = true
            }
        });
        var seeder = CreateSeeder("/srv/aurena/music");

        await seeder.StartAsync(CancellationToken.None);

        await _mediaPoolService.DidNotReceiveWithAnyArgs().AddAsync(default!, default!, default);
    }

    private DefaultMediaPoolSeeder CreateSeeder(string? defaultRootPath)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MediaPools:DefaultRootPath"] = defaultRootPath
            })
            .Build();
        return new DefaultMediaPoolSeeder(_mediaPoolService, configuration);
    }
}