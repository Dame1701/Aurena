// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.LoudnessAnalysis;

namespace RetroFormats.Plugin.Tests;

// The scoped half of the retro loudness source: what the collection context menu's "Analyse loudness" asks
// for. The pool sweep resumes (a finished collection must not be re-measured on every scan); an explicit
// per-collection request forces, because the user asking for it means "measure it now".
public sealed class RetroLoudnessGroupSourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly FakeLoudnessStore _loudness = new();
    private readonly ServiceProvider _provider;

    public RetroLoudnessGroupSourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<RetroContext>(o => o.UseSqlite(_connection));
        services.AddScoped<RetroRepository>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<RetroContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Forced_scope_re_measures_a_collection_that_is_already_fully_deep_analysed()
    {
        // The collection the sweep would skip entirely. Forcing is the point of the menu action: without it,
        // right-clicking a finished collection would silently do nothing.
        var collection = RetroCollectionId.Generate();
        var seeded = await SeedAsync(collection, ("Cybernoid.sid", 0), ("Cybernoid.sid", 1));
        foreach (var track in seeded)
        {
            _loudness.MarkDeepAnalysed(track.Id);
        }

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(collection.ToString(), true), default);

        // One module = one group, both its subsongs measured together (they share an album gain).
        var group = Assert.Single(set.Groups);
        Assert.Equal(2, group.Tracks.Length);
        Assert.Equal(RetroTrack.Source, group.SourceId);
    }

    [Fact]
    public async Task Unforced_scope_yields_nothing_for_a_collection_that_is_already_fully_deep_analysed()
    {
        var collection = RetroCollectionId.Generate();
        var seeded = await SeedAsync(collection, ("Cybernoid.sid", 0));
        _loudness.MarkDeepAnalysed(seeded[0].Id);

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(collection.ToString(), false), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public async Task Scope_covers_only_the_requested_collection()
    {
        var wanted = RetroCollectionId.Generate();
        var other = RetroCollectionId.Generate();
        await SeedAsync(wanted, ("Cybernoid.sid", 0));
        await SeedAsync(other, ("Delta.sid", 0));

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(wanted.ToString(), true), default);

        var group = Assert.Single(set.Groups);
        Assert.Equal("Cybernoid.sid", Assert.Single(group.Tracks).FilePath);
    }

    [Fact]
    public async Task Scope_carries_no_display_label_so_it_feeds_no_scan_tab_found_list()
    {
        // A per-collection run is not a scan; a label would put an "Analysed" row in the Scan tab of a pool
        // nobody is scanning.
        var collection = RetroCollectionId.Generate();
        await SeedAsync(collection, ("Cybernoid.sid", 0));

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(collection.ToString(), true), default);

        Assert.Null(Assert.Single(set.Groups).Label);
    }

    [Fact]
    public async Task Scope_yields_nothing_when_the_collection_no_longer_exists()
    {
        await SeedAsync(RetroCollectionId.Generate(), ("Cybernoid.sid", 0));

        var set = await Sut().BuildScopeGroupsAsync(
            new LoudnessAnalysisScope(RetroCollectionId.Generate().ToString(), true), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public async Task Scope_yields_nothing_for_a_key_that_is_not_a_collection_id()
    {
        // The key is opaque to the engine, so a source must tolerate one meant for someone else.
        await SeedAsync(RetroCollectionId.Generate(), ("Cybernoid.sid", 0));

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope("not-a-collection-id", true), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public void Source_id_is_the_retro_loudness_store_key()
    {
        // How the scoped node picks this source out of the registered ones.
        Assert.Equal(RetroTrack.Source, Sut().SourceId);
    }

    private RetroLoudnessGroupSource Sut()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            _loudness,
            NullLogger<RetroLoudnessGroupSource>.Instance);

    private async Task<List<RetroTrack>> SeedAsync(
        RetroCollectionId collection, params (string File, int Subsong)[] subsongs)
    {
        var tracks = subsongs
            .Select(s => new RetroTrack(s.File)
            {
                MediaPoolId = MediaPoolId.Generate(),
                CollectionId = collection,
                SubsongIndex = s.Subsong,
                Duration = TimeSpan.FromSeconds(90)
            })
            .ToList();

        await using var context = new RetroContext(_provider.GetRequiredService<DbContextOptions<RetroContext>>());
        context.Tracks.AddRange(tracks);
        await context.SaveChangesAsync();
        return tracks;
    }

    // Only the two reads the resume predicate makes; a subsong is "already deep" when it carries a
    // DeepAnalysis-origin measurement.
    private sealed class FakeLoudnessStore : ILoudnessService
    {
        private readonly Dictionary<TrackId, Loudness> _stored = [];

        public void MarkDeepAnalysed(TrackId trackId)
            => _stored[trackId] = new Loudness(-5, -5, 0.9, 0.9, -13, -18, LoudnessOrigin.DeepAnalysis);

        public Loudness? GetLoudness(SourceId sourceId, TrackId trackId) => _stored.GetValueOrDefault(trackId);

        public LoudnessState GetState(SourceId sourceId, TrackId trackId)
            => _stored.ContainsKey(trackId) ? LoudnessState.Analysed : LoudnessState.Unanalysed;

        public Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness)
            => Task.CompletedTask;

        public Task SetFailedAsync(SourceId sourceId, TrackId trackId) => Task.CompletedTask;

        public Task LoadAsync() => Task.CompletedTask;
    }
}
