// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Tests.Services;

// Pins the durable "Up Next" store over Aud_PlayQueueEntry: entries round-trip head-first, and a replace makes
// the table an exact mirror of the given set (no leftovers from a previous, longer queue).
public sealed class PlayQueueStoreTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public PlayQueueStoreTests()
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

    private PlayQueueStore NewStore() => new(_provider.GetRequiredService<IServiceScopeFactory>());

    private static PlayQueueEntry Entry(string name) => new()
    {
        EntryId = Guid.NewGuid(),
        CollectionId = Guid.NewGuid(),
        CollectionName = "Album",
        SourceId = SharedTestData.Source,
        TrackId = TrackId.Generate(),
        TrackName = name,
        MediaPoolId = MediaPoolId.Generate(),
        FilePath = $"Artist/Album/{name}.flac",
        DurationTicks = TimeSpan.FromMinutes(3).Ticks,
        SubsongIndex = 0
    };

    [Fact]
    public async Task Replace_ThenLoad_RoundTripsInOrder()
    {
        // Arrange
        var store = NewStore();
        var a = Entry("A");
        var b = Entry("B");

        // Act
        await store.ReplaceAsync([a, b]);
        var loaded = await store.LoadAsync();

        // Assert — head-first, with the self-contained fields preserved.
        Assert.Collection(loaded,
            e => Assert.Equal("A", e.TrackName),
            e => Assert.Equal("B", e.TrackName));
        Assert.Equal(a.EntryId, loaded[0].EntryId);
        Assert.Equal(a.TrackId, loaded[0].TrackId);
        Assert.Equal(a.MediaPoolId, loaded[0].MediaPoolId);
        Assert.Equal(a.FilePath, loaded[0].FilePath);
        Assert.Equal(0, loaded[0].Position);
        Assert.Equal(1, loaded[1].Position);
    }

    [Fact]
    public async Task Replace_OverwritesPreviousQueue_LeavingNoLeftovers()
    {
        // Arrange — a longer queue saved first.
        var store = NewStore();
        await store.ReplaceAsync([Entry("A"), Entry("B"), Entry("C")]);

        // Act — replace with a shorter one.
        var only = Entry("Z");
        await store.ReplaceAsync([only]);
        var loaded = await store.LoadAsync();

        // Assert — the table mirrors exactly the new set.
        var entry = Assert.Single(loaded);
        Assert.Equal("Z", entry.TrackName);
        Assert.Equal(only.EntryId, entry.EntryId);
    }

    [Fact]
    public async Task Load_EmptyWhenNothingSaved()
        => Assert.Empty(await NewStore().LoadAsync());
}