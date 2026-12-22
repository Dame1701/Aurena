// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Tests.Services;

// Pins the remote client's saved play-queue store (the Subsonic savePlayQueue/getPlayQueue state) over
// Aud_RemotePlayQueue: round-trips per user, and re-saving the same user overwrites in place.
public sealed class RemotePlayQueueStoreTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public RemotePlayQueueStoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AurenaContext>(o => o.UseSqlite(_connection));
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AurenaContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    private RemotePlayQueueStore NewStore() => new(_provider.GetRequiredService<IServiceScopeFactory>());

    [Fact]
    public async Task Save_ThenLoad_RoundTrips()
    {
        // Arrange
        var store = NewStore();
        var queue = new RemotePlayQueue
        {
            Username = "dave",
            TrackIds = "t1\nt2\nt3",
            CurrentTrackId = "t2",
            PositionMs = 42000,
            ChangedBy = "DSub",
            ChangedUtc = new DateTime(2026, 8, 12, 10, 0, 0, DateTimeKind.Utc)
        };

        // Act
        await store.SaveAsync(queue);
        var loaded = await store.LoadAsync("dave");

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("t1\nt2\nt3", loaded!.TrackIds);
        Assert.Equal("t2", loaded.CurrentTrackId);
        Assert.Equal(42000, loaded.PositionMs);
        Assert.Equal("DSub", loaded.ChangedBy);
    }

    [Fact]
    public async Task Save_Twice_OverwritesInPlace()
    {
        // Arrange
        var store = NewStore();
        await store.SaveAsync(new RemotePlayQueue
        {
            Username = "dave",
            TrackIds = "t1\nt2",
            PositionMs = 1000
        });

        // Act — the same user saves a new queue.
        await store.SaveAsync(new RemotePlayQueue
        {
            Username = "dave",
            TrackIds = "x9",
            CurrentTrackId = "x9",
            PositionMs = 5
        });
        var loaded = await store.LoadAsync("dave");

        // Assert — replaced, not appended.
        Assert.Equal("x9", loaded!.TrackIds);
        Assert.Equal("x9", loaded.CurrentTrackId);
        Assert.Equal(5, loaded.PositionMs);
    }

    [Fact]
    public async Task Load_UnknownUser_ReturnsNull()
        => Assert.Null(await NewStore().LoadAsync("nobody"));
}