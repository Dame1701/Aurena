// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Repository;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Aurena.Tests.Infrastructure;

// Exercises MediaPoolRepository against in-memory SQLite. The notable behaviour is SetDefaultAsync,
// which must make exactly one pool the default and clear the rest.
public sealed class MediaPoolRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AurenaContext> _options;

    public MediaPoolRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AurenaContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new AurenaContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private AurenaContext NewContext()
        => new(_options);

    private async Task<MediaPool> SeedAsync(string name, string root, bool isDefault = false)
    {
        var pool = new MediaPool
        {
            Name = name,
            RootPath = root,
            IsDefault = isDefault
        };
        await using var context = NewContext();
        new MediaPoolRepository(context).Add(pool);
        await context.SaveChangesAsync();
        return pool;
    }

    [Fact]
    public async Task Add_ThenGetById_ReturnsThePool()
    {
        // Arrange
        var pool = await SeedAsync("Main", "/music");

        // Act
        await using var context = NewContext();
        var loaded = await new MediaPoolRepository(context).GetByIdAsync(pool.Id);

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("Main", loaded!.Name);
        Assert.Equal("/music", loaded.RootPath);
    }

    [Fact]
    public async Task GetAll_ReturnsEveryPool()
    {
        // Arrange
        await SeedAsync("A", "/a");
        await SeedAsync("B", "/b");

        // Act
        await using var context = NewContext();
        var all = await new MediaPoolRepository(context).GetAllAsync();

        // Assert
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task Update_ChangesScalarValues()
    {
        // Arrange
        var pool = await SeedAsync("Old", "/old");
        pool.Name = "New";
        pool.RootPath = "/new";

        // Act
        await using (var context = NewContext())
        {
            await new MediaPoolRepository(context).UpdateAsync(pool);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = await new MediaPoolRepository(read).GetByIdAsync(pool.Id);
        Assert.Equal("New", loaded!.Name);
        Assert.Equal("/new", loaded.RootPath);
    }

    [Fact]
    public async Task Update_UnknownPool_IsNoOp()
    {
        // Arrange
        var orphan = new MediaPool
        {
            Name = "Ghost",
            RootPath = "/ghost"
        };

        // Act / Assert — updating a pool that was never persisted must not throw or create a row.
        await using var context = NewContext();
        await new MediaPoolRepository(context).UpdateAsync(orphan);
        Assert.Null(await new MediaPoolRepository(context).GetByIdAsync(orphan.Id));
    }

    [Fact]
    public async Task Delete_RemovesThePool()
    {
        // Arrange
        var pool = await SeedAsync("Doomed", "/doomed");

        // Act
        await using (var context = NewContext())
        {
            await new MediaPoolRepository(context).DeleteAsync(pool.Id);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        Assert.Null(await new MediaPoolRepository(read).GetByIdAsync(pool.Id));
    }

    [Fact]
    public async Task Kind_RoundTrips()
    {
        // Arrange — a network kind (SMB) persisted and reloaded must keep its kind, proving the column
        // stores the enum rather than silently dropping it back to the default.
        var pool = new MediaPool
        {
            Name = "Share",
            RootPath = "/mnt/share",
            Kind = PoolKind.Smb
        };
        await using (var context = NewContext())
        {
            new MediaPoolRepository(context).Add(pool);
            await context.SaveChangesAsync();
        }

        // Act
        await using var read = NewContext();
        var loaded = await new MediaPoolRepository(read).GetByIdAsync(pool.Id);

        // Assert
        Assert.Equal(PoolKind.Smb, loaded!.Kind);
    }

    [Fact]
    public async Task NetworkDescriptor_RoundTrips()
    {
        // Arrange — an SMB pool carries its connection descriptor (host/share/username); the password is
        // never a column, so it isn't part of this. All three must survive persist + reload.
        var pool = new MediaPool
        {
            Name = "NAS",
            RootPath = string.Empty,
            Kind = PoolKind.Smb,
            Host = "nas.local",
            ShareOrExport = "music",
            Username = "damien"
        };
        await using (var context = NewContext())
        {
            new MediaPoolRepository(context).Add(pool);
            await context.SaveChangesAsync();
        }

        // Act
        await using var read = NewContext();
        var loaded = await new MediaPoolRepository(read).GetByIdAsync(pool.Id);

        // Assert
        Assert.Equal("nas.local", loaded!.Host);
        Assert.Equal("music", loaded.ShareOrExport);
        Assert.Equal("damien", loaded.Username);
    }

    [Fact]
    public async Task Kind_BackfillsToLocalFolder_ForRowsThatPredateTheColumn()
    {
        // Arrange — insert a row the way a pre-Kind database would have, omitting the Kind column entirely.
        // The DEFAULT 'LocalFolder' the migration added must fill it in, so an existing local pool keeps
        // working after upgrade rather than deserialising to a null/invalid kind.
        await using (var context = NewContext())
        {
            await context.Database.ExecuteSqlRawAsync(
                "INSERT INTO Aud_MediaPool (Id, Name, RootPath, IsDefault, ScanFiles) " +
                "VALUES ('11111111-1111-1111-1111-111111111111', 'Legacy', '/legacy', 0, 1)");
        }

        // Act
        await using var read = NewContext();
        var legacy = (await new MediaPoolRepository(read).GetAllAsync()).Single(p => p.Name == "Legacy");

        // Assert
        Assert.Equal(PoolKind.LocalFolder, legacy.Kind);
    }

    [Fact]
    public async Task SetDefault_MakesExactlyOnePoolDefault()
    {
        // Arrange
        var a = await SeedAsync("A", "/a", true);
        var b = await SeedAsync("B", "/b");
        var c = await SeedAsync("C", "/c");

        // Act
        await using (var context = NewContext())
        {
            await new MediaPoolRepository(context).SetDefaultAsync(b.Id);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var all = await new MediaPoolRepository(read).GetAllAsync();
        Assert.Single(all, p => p.IsDefault);
        Assert.True(all.Single(p => p.Id == b.Id).IsDefault);
        Assert.False(all.Single(p => p.Id == a.Id).IsDefault);
        Assert.False(all.Single(p => p.Id == c.Id).IsDefault);
    }
}