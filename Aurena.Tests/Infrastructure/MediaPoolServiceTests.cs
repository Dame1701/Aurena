// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Repository;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Aurena.Tests.Infrastructure;

// MediaPoolService is a singleton cache + write-through over the (internal) IMediaPoolRepository. These
// tests wire a real in-memory repository through a ServiceProvider and a synchronous bus, then pin the
// cache priming, the path-resolution helpers, and the reload-and-publish behaviour after each mutation.
public sealed class MediaPoolServiceTests : IDisposable
{
    private readonly SyncBus _bus = new();
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public MediaPoolServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        services.AddUnitOfWork<AurenaContext>();
        services.AddScoped<IMediaPoolRepository, MediaPoolRepository>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private MediaPoolService CreateService()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), _bus, NullLogger<MediaPoolService>.Instance);

    private bool PublishedChange()
        => _bus.Published.OfType<MediaPoolsChangedEvent>().Any();

    // ── Add / read ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Add_PersistsPool_PublishesChange_AndReturnsItWithId()
    {
        // Arrange
        var service = CreateService();

        // Act
        var pool = await service.AddAsync("Main", "/music", false);

        // Assert
        Assert.NotEqual(MediaPoolId.Empty, pool.Id);
        Assert.True(PublishedChange());
        var all = await service.GetAllAsync();
        Assert.Single(all);
        Assert.Equal("Main", all[0].Name);
    }

    [Fact]
    public async Task GetById_ReturnsPool_OrNullWhenAbsent()
    {
        // Arrange
        var service = CreateService();
        var pool = await service.AddAsync("Main", "/music", false);

        // Act / Assert
        Assert.Equal("Main", service.GetById(pool.Id)!.Name);
        Assert.Null(service.GetById(MediaPoolId.Generate()));
    }

    [Fact]
    public async Task GetAll_PrimesCache_AndReflectsSeededRepository()
    {
        // Arrange — seed straight through the repository (bypassing the service's cache).
        using (var scope = _provider.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IMediaPoolRepository>();
            repo.Add(new MediaPool
            {
                Name = "Seeded",
                RootPath = "/seed"
            });
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AurenaContext>>().SaveChangesAsync();
        }

        // Act — first read loads the cache from the repository.
        var all = await CreateService().GetAllAsync();

        // Assert
        Assert.Single(all);
        Assert.Equal("Seeded", all[0].Name);
    }

    // ── Default handling ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Add_AsDefault_ClearsPreviousDefault()
    {
        // Arrange
        var service = CreateService();
        var first = await service.AddAsync("First", "/a", true);

        // Act — a second default add demotes the first.
        var second = await service.AddAsync("Second", "/b", true);

        // Assert
        var all = await service.GetAllAsync();
        Assert.False(all.Single(p => p.Id == first.Id).IsDefault);
        Assert.True(all.Single(p => p.Id == second.Id).IsDefault);
    }

    // ── Path resolution ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Resolve_CombinesRelativePathWithPoolRoot()
    {
        // Arrange
        var service = CreateService();
        var pool = await service.AddAsync("Main", "/music", false);

        // Act
        var resolved = service.Resolve(pool.Id, "Artist/Album/01.flac");

        // Assert
        Assert.Equal(Path.Combine("/music", "Artist", "Album", "01.flac"), resolved);
    }

    [Fact]
    public async Task Resolve_UnknownPool_ReturnsPathUnchanged()
    {
        // Arrange — prime the (empty) cache as the startup initializer would, so the synchronous
        // Resolve below hits the lock-free fast path rather than the assert-guarded blocking load.
        var service = CreateService();
        await service.GetAllAsync();

        // Act / Assert — with no matching pool the relative path is returned as-is.
        Assert.Equal("rel/path.flac", service.Resolve(MediaPoolId.Generate(), "rel/path.flac"));
    }

    [Fact]
    public async Task ToRelative_StripsPoolRoot()
    {
        // Arrange
        var service = CreateService();
        var pool = await service.AddAsync("Main", "/music", false);

        // Act
        var relative = service.ToRelative(pool.Id, Path.Combine("/music", "Artist", "Album", "01.flac"));

        // Assert
        Assert.Equal("Artist/Album/01.flac", relative);
    }

    [Fact]
    public async Task ResolvePath_FileTrack_ResolvesViaItsPool()
    {
        // Arrange
        var service = CreateService();
        var pool = await service.AddAsync("Main", "/music", false);
        var track = Substitute.For<IFileTrack>();
        track.MediaPoolId.Returns(pool.Id);
        track.FilePath.Returns("Artist/Album/01.flac");

        // Act
        var resolved = service.ResolvePath(track);

        // Assert
        Assert.Equal(Path.Combine("/music", "Artist", "Album", "01.flac"), resolved);
    }

    [Fact]
    public void ResolvePath_NonFileTrack_ReturnsFilePathUnchanged()
    {
        // Arrange — a plain ITrack (e.g. a URL-backed podcast episode) carries no pool.
        var track = Substitute.For<ITrack>();
        track.FilePath.Returns("https://example.com/stream.mp3");

        // Act / Assert
        Assert.Equal("https://example.com/stream.mp3", CreateService().ResolvePath(track));
    }

    // ── Mutation publishes ───────────────────────────────────────────────────────

    [Fact]
    public async Task Update_PersistsAndPublishesChange()
    {
        // Arrange
        var service = CreateService();
        var pool = await service.AddAsync("Old", "/old", false);
        _bus.Published.Clear();

        pool.Name = "New";
        pool.RootPath = "/new";

        // Act
        await service.UpdateAsync(pool);

        // Assert
        Assert.True(PublishedChange());
        Assert.Equal("New", service.GetById(pool.Id)!.Name);
        Assert.Equal("/new", service.GetById(pool.Id)!.RootPath);
    }

    [Fact]
    public async Task Delete_RemovesPoolAndPublishesChange()
    {
        // Arrange — two pools, so removing one is allowed (the last-pool backstop only fires when one remains).
        var service = CreateService();
        await service.AddAsync("Keep", "/keep", true);
        var pool = await service.AddAsync("Doomed", "/doomed", false);
        _bus.Published.Clear();

        // Act
        await service.DeleteAsync(pool.Id);

        // Assert
        Assert.True(PublishedChange());
        Assert.Null(service.GetById(pool.Id));
    }

    [Fact]
    public async Task Delete_LastRemainingPool_IsRejected_AndPoolSurvives()
    {
        // Arrange — a single pool: deleting it would leave the library with nowhere to live and re-arm the
        // first-run empty state/wizard, so the service refuses even though the editor UI already guards this.
        var service = CreateService();
        var only = await service.AddAsync("Only", "/only", true);
        _bus.Published.Clear();

        // Act / Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(only.Id));
        Assert.NotNull(service.GetById(only.Id));
        Assert.False(PublishedChange());
    }

    [Fact]
    public async Task SetDefault_MarksPoolDefaultAndPublishesChange()
    {
        // Arrange
        var service = CreateService();
        var a = await service.AddAsync("A", "/a", false);
        var b = await service.AddAsync("B", "/b", false);
        _bus.Published.Clear();

        // Act
        await service.SetDefaultAsync(b.Id);

        // Assert
        Assert.True(PublishedChange());
        var all = await service.GetAllAsync();
        Assert.True(all.Single(p => p.Id == b.Id).IsDefault);
        Assert.False(all.Single(p => p.Id == a.Id).IsDefault);
    }
}