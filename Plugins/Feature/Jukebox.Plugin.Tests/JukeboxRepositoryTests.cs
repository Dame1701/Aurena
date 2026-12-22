// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Jukebox;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Jukebox.Plugin.Tests;

// Exercises JukeboxRepository queue persistence against a real (in-memory) SQLite database. The focus
// is the ReplaceQueueAsync reconcile: it must round-trip order, and re-persisting an overlapping set
// (the common case — the same entries with new positions on every queue change) must update in place
// rather than delete-then-re-add the same key, which would throw a tracking conflict.
public sealed class JukeboxRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<JukeboxContext> _options;

    public JukeboxRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<JukeboxContext>().UseSqlite(_connection).Options;

        using var context = new JukeboxContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _connection.Dispose();
    }

    [Fact]
    public async Task ReplaceQueue_PersistsEntriesInOrder()
    {
        await ReplaceAsync(Entry("A"), Entry("B"), Entry("C"));

        var loaded = await LoadAsync();
        Assert.Equal(["A", "B", "C"], loaded.Select(e => e.Username).ToList());
    }

    [Fact]
    public async Task ReplaceQueue_OverlappingSet_ReordersAddsAndRemovesWithoutConflict()
    {
        var a = Entry("A");
        var b = Entry("B");
        var c = Entry("C");
        await ReplaceAsync(a, b, c);

        // Re-persist: drop B, reorder C ahead of A, append a new D. A and C keep their EntryIds, so the
        // reconcile must update their positions in place (no delete+re-add of the same key).
        var d = Entry("D");
        await ReplaceAsync(c, a, d);

        var loaded = await LoadAsync();
        Assert.Equal(["C", "A", "D"], loaded.Select(e => e.Username).ToList());
        Assert.Equal([c.EntryId, a.EntryId, d.EntryId], loaded.Select(e => e.EntryId).ToList());
    }

    [Fact]
    public async Task ReplaceQueue_RepersistingSameEntries_IsIdempotent()
    {
        var a = Entry("A");
        var b = Entry("B");
        await ReplaceAsync(a, b);
        await ReplaceAsync(a, b); // same set again — must not throw a duplicate-key tracking conflict

        var loaded = await LoadAsync();
        Assert.Equal([a.EntryId, b.EntryId], loaded.Select(e => e.EntryId).ToList());
    }

    [Fact]
    public async Task ReplaceQueue_Empty_ClearsThePersistedQueue()
    {
        await ReplaceAsync(Entry("A"), Entry("B"));
        await ReplaceAsync();

        Assert.Empty(await LoadAsync());
    }

    [Fact]
    public async Task LoadQueue_RoundTripsAllFields()
    {
        var entry = new JukeboxEntry(
            Guid.NewGuid(), "user-1", "Ada", Guid.NewGuid(), 4,
            "Some Track", "Some Artist", "Some Album", "/art/cover.jpg", 213.5,
            new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        await ReplaceAsync(entry);

        var loaded = Assert.Single(await LoadAsync());
        Assert.Equal(entry, loaded);
    }

    private async Task ReplaceAsync(params JukeboxEntry[] entries)
    {
        await using var context = new JukeboxContext(_options);
        await new JukeboxRepository(context).ReplaceQueueAsync(entries);
        await context.SaveChangesAsync();
    }

    private async Task<IReadOnlyList<JukeboxEntry>> LoadAsync()
    {
        await using var context = new JukeboxContext(_options);
        return await new JukeboxRepository(context).LoadQueueAsync();
    }

    private static JukeboxEntry Entry(string username)
        => new(
            Guid.NewGuid(), $"{username}-id", username, Guid.NewGuid(), 0,
            $"{username}-track", null, null, null, null, DateTime.UtcNow);
}