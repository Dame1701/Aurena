// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.LoudnessAnalysis;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Workflow.Abstractions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using TrackEntity = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// The scoped half of the album loudness source: what the album context menu's "Analyse loudness" asks for.
// The pool sweep resumes (it must never re-measure a finished album on every scan); an explicit per-album
// request is the opposite — it forces, because the user asking for it means "measure it now".
public sealed class AlbumLoudnessGroupSourceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly FakeLoudnessStore _loudness = new();
    private readonly MediaPool _pool = new()
    {
        Id = MediaPoolId.Generate(),
        Name = "Music",
        RootPath = "/music"
    };

    private readonly ServiceProvider _provider;

    public AlbumLoudnessGroupSourceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();

        var services = new ServiceCollection();
        services.AddDbContext<AlbumContext>(o => o.UseSqlite(_connection));
        services.AddAlbumRepository();
        services.AddUnitOfWork<AlbumContext>();
        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<AlbumContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Forced_scope_re_measures_an_album_that_is_already_fully_deep_analysed()
    {
        // The album the sweep would skip entirely — every track deep-analysed already. Forcing is the whole
        // point of the menu action: without it, right-clicking a finished album would silently do nothing.
        var album = await SeedAlbumAsync("Dreams", "01.flac", "02.flac");
        foreach (var track in album.Tracks)
        {
            _loudness.MarkDeepAnalysed(track.Id);
        }

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), true), default);

        var group = Assert.Single(set.Groups);
        Assert.Equal(2, group.Tracks.Length);
        Assert.Equal(AlbumFacetMapper.Source, group.SourceId);
    }

    [Fact]
    public async Task Unforced_scope_yields_nothing_for_an_album_that_is_already_fully_deep_analysed()
    {
        // Same album, force off: the shared resume predicate applies exactly as it does for the pool sweep.
        var album = await SeedAlbumAsync("Dreams", "01.flac", "02.flac");
        foreach (var track in album.Tracks)
        {
            _loudness.MarkDeepAnalysed(track.Id);
        }

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), false), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public async Task Scope_resolves_track_paths_against_the_albums_media_pool_root()
    {
        var album = await SeedAlbumAsync("Dreams", "Dreams/01.flac");

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), true), default);

        var track = Assert.Single(Assert.Single(set.Groups).Tracks);
        Assert.Equal(Path.Combine("/music", "Dreams", "01.flac"), track.FilePath);
    }

    [Fact]
    public async Task Scope_lists_tracks_in_the_order_the_track_list_shows_them()
    {
        // The group's order is the order the measurer works through it, and each committed measurement lights
        // its row's badge — so an out-of-order group makes the badges appear to fill in at random. The album's
        // own canonical order (disc, then index) is what the track list draws, so that is what we hand over.
        // Seeded deliberately shuffled: the repository read has no ORDER BY, so what comes back is row order.
        var album = await SeedShuffledAlbumAsync(
            ("03.flac", 1, 3), ("01.flac", 1, 1), ("d2-01.flac", 2, 1), ("02.flac", 1, 2));

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), true), default);

        var group = Assert.Single(set.Groups);
        Assert.Equal(
            [
                Path.Combine("/music", "01.flac"), Path.Combine("/music", "02.flac"),
                Path.Combine("/music", "03.flac"), Path.Combine("/music", "d2-01.flac")
            ],
            group.Tracks.Select(t => t.FilePath));
    }

    [Fact]
    public async Task Scope_carries_no_display_label_so_it_feeds_no_scan_tab_found_list()
    {
        // A per-album run is not a scan. A label would make the measurer publish LoudnessGroupAnalysedEvent,
        // putting an "Analysed" row in the Scan tab of a pool nobody is scanning — a phantom scan.
        var album = await SeedAlbumAsync("Dreams", "01.flac");

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), true), default);

        Assert.Null(Assert.Single(set.Groups).Label);
    }

    [Fact]
    public async Task Scope_yields_nothing_when_the_album_no_longer_exists()
    {
        // Deleted between submit and run (or a workflow replayed after the album went away): an outcome, not
        // a fault — the node re-derives at run time precisely so this is possible.
        await SeedAlbumAsync("Dreams", "01.flac");

        var set = await Sut().BuildScopeGroupsAsync(
            new LoudnessAnalysisScope(AlbumId.Generate().ToString(), true), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public async Task Scope_yields_nothing_for_a_key_that_is_not_an_album_id()
    {
        // The key is opaque to the engine, so a source must tolerate one meant for someone else.
        await SeedAlbumAsync("Dreams", "01.flac");

        var set = await Sut().BuildScopeGroupsAsync(new LoudnessAnalysisScope("not-an-album-id", true), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public async Task Scope_yields_nothing_when_the_albums_media_pool_is_gone()
    {
        // Without the pool root the track paths stay pool-relative, which the analyser cannot open; every track
        // would then be recorded as terminally Failed and never resume. No group is the honest answer.
        var album = await SeedAlbumAsync("Dreams", "01.flac");

        var set = await Sut(poolPresent: false)
            .BuildScopeGroupsAsync(new LoudnessAnalysisScope(album.Id.ToString(), true), default);

        Assert.Empty(set.Groups);
    }

    [Fact]
    public void Source_id_is_the_albums_loudness_store_key()
    {
        // How the scoped node picks this source out of the registered ones.
        Assert.Equal(AlbumFacetMapper.Source, Sut().SourceId);
    }

    private AlbumLoudnessGroupSource Sut(bool poolPresent = true)
    {
        var pools = Substitute.For<IMediaPoolService>();
        if (poolPresent)
        {
            pools.GetById(_pool.Id).Returns(_pool);
        }

        return new AlbumLoudnessGroupSource(
            _provider.GetRequiredService<IServiceScopeFactory>(), pools, _loudness);
    }

    // An album whose rows land in the database in an order that is not the display order — a real album
    // scanned out of directory order, or a disc 2 walked first.
    private async Task<AlbumEntity> SeedShuffledAlbumAsync(
        params (string Path, int Disc, int Index)[] tracks)
    {
        var album = new AlbumEntity("Shuffled", "Artist", 1990)
        {
            MediaPoolId = _pool.Id,
            DirectoryPath = "Shuffled"
        };
        foreach (var (path, disc, index) in tracks)
        {
            album.Tracks.Add(new TrackEntity(path)
            {
                AlbumId = album.Id,
                Name = path,
                Index = index,
                DiscNumber = disc,
                Duration = TimeSpan.FromSeconds(180)
            });
        }

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return album;
    }

    private async Task<AlbumEntity> SeedAlbumAsync(string name, params string[] trackPaths)
    {
        var album = new AlbumEntity(name, "Artist", 1990)
        {
            MediaPoolId = _pool.Id,
            DirectoryPath = name
        };
        for (var i = 0; i < trackPaths.Length; i++)
        {
            album.Tracks.Add(new TrackEntity(trackPaths[i])
            {
                AlbumId = album.Id,
                Name = $"Track {i + 1}",
                Index = i + 1,
                Duration = TimeSpan.FromSeconds(180)
            });
        }

        using var scope = _provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAlbumWriter>().AddOrUpdateAsync(album);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork<AlbumContext>>().SaveChangesAsync();
        return album;
    }

    // Only the two reads the resume predicate makes; a track is "already deep" when it carries a
    // DeepAnalysis-origin measurement.
    private sealed class FakeLoudnessStore : ILoudnessService
    {
        private readonly Dictionary<TrackId, Loudness> _stored = [];

        public Loudness? GetLoudness(SourceId sourceId, TrackId trackId) => _stored.GetValueOrDefault(trackId);

        public LoudnessState GetState(SourceId sourceId, TrackId trackId)
            => _stored.ContainsKey(trackId) ? LoudnessState.Analysed : LoudnessState.Unanalysed;

        public Task SetLoudnessAsync(SourceId sourceId, TrackId trackId, Loudness loudness)
            => Task.CompletedTask;

        public Task SetFailedAsync(SourceId sourceId, TrackId trackId) => Task.CompletedTask;

        public Task LoadAsync() => Task.CompletedTask;

        public void MarkDeepAnalysed(TrackId trackId)
            => _stored[trackId] = new Loudness(-5, -5, 0.9, 0.9, -13, -18, LoudnessOrigin.DeepAnalysis);
    }
}