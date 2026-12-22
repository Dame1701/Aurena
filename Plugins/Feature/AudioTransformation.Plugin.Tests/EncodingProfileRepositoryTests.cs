// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Data.Repository;
using AudioTransformation.Plugin.Encoding;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AudioTransformation.Plugin.Tests;

// CRUD coverage for EncodingProfileRepository against in-memory SQLite. The notable behaviour is
// AddAsync assigning a fresh Guid, and DeleteAsync being a no-op for an unknown id.
public sealed class EncodingProfileRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<EncodingProfileContext> _options;

    public EncodingProfileRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<EncodingProfileContext>()
            .UseSqlite(_connection)
            .Options;

        using var context = new EncodingProfileContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    private EncodingProfileContext NewContext()
        => new(_options);

    private static EncodingProfile Profile(string name, EncodingFormat format = EncodingFormat.Flac)
        => new()
        {
            Name = name,
            Format = format,
            Data = "{}"
        };

    [Fact]
    public async Task Add_AssignsIdAndPersists()
    {
        // Arrange / Act
        EncodingProfile added;
        await using (var context = NewContext())
        {
            added = new EncodingProfileRepository(context).Add(Profile("CD Quality"));
            await context.SaveChangesAsync();
        }

        // Assert
        Assert.NotEqual(Guid.Empty, added.Id);
        await using var read = NewContext();
        var all = await new EncodingProfileRepository(read).GetAllAsync();
        Assert.Single(all);
        Assert.Equal("CD Quality", all[0].Name);
    }

    [Fact]
    public async Task GetAll_ReturnsEveryProfile()
    {
        // Arrange
        await using (var context = NewContext())
        {
            var repo = new EncodingProfileRepository(context);
            repo.Add(Profile("A"));
            repo.Add(Profile("B"));
            await context.SaveChangesAsync();
        }

        // Act
        await using var read = NewContext();
        var all = await new EncodingProfileRepository(read).GetAllAsync();

        // Assert
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task Update_ChangesStoredValues()
    {
        // Arrange
        EncodingProfile profile;
        await using (var context = NewContext())
        {
            profile = new EncodingProfileRepository(context).Add(Profile("Old"));
            await context.SaveChangesAsync();
        }

        profile.Name = "New";
        profile.Format = EncodingFormat.Mp3;

        // Act
        await using (var context = NewContext())
        {
            new EncodingProfileRepository(context).Update(profile);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        var loaded = (await new EncodingProfileRepository(read).GetAllAsync()).Single();
        Assert.Equal("New", loaded.Name);
        Assert.Equal(EncodingFormat.Mp3, loaded.Format);
    }

    [Fact]
    public async Task Delete_RemovesProfile()
    {
        // Arrange
        EncodingProfile profile;
        await using (var context = NewContext())
        {
            profile = new EncodingProfileRepository(context).Add(Profile("Doomed"));
            await context.SaveChangesAsync();
        }

        // Act
        await using (var context = NewContext())
        {
            await new EncodingProfileRepository(context).DeleteAsync(profile.Id);
            await context.SaveChangesAsync();
        }

        // Assert
        await using var read = NewContext();
        Assert.Empty(await new EncodingProfileRepository(read).GetAllAsync());
    }

    [Fact]
    public async Task Delete_UnknownId_IsNoOp()
    {
        // Arrange / Act / Assert — deleting a profile that does not exist must not throw.
        await using var context = NewContext();
        await new EncodingProfileRepository(context).DeleteAsync(Guid.NewGuid());
    }
}