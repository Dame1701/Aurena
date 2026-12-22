// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Data.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Services;

public sealed class LoudnessServiceTests : IDisposable
{
    private static readonly SourceId Source = SharedTestData.Source;
    private static readonly Loudness Sample = new(
        -6.5,
        -4.2,
        0.98,
        1.01,
        -11.5,
        -18.0,
        LoudnessOrigin.DeepAnalysis);

    private readonly SyncBus _bus = new();

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;

    public LoudnessServiceTests()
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

    private LoudnessService NewService()
        => new(
            _provider.GetRequiredService<IServiceScopeFactory>(), _bus, NullLogger<LoudnessService>.Instance);

    [Fact]
    public async Task SetLoudnessAsync_persists_and_is_readable()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetLoudnessAsync(Source, trackId, Sample);

        // Assert
        Assert.Equal(Sample, service.GetLoudness(Source, trackId));
        Assert.Equal(Sample, await StoredLoudnessAsync(trackId));
    }

    [Fact]
    public async Task SetLoudnessAsync_overwrites_an_existing_measurement()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetLoudnessAsync(Source, trackId, Sample);
        var reanalysed = Sample with
        {
            TrackGainDb = -3.0,
            IntegratedLufs = -15.0
        };

        // Act — a re-analysis writes over the prior row rather than adding a second.
        await service.SetLoudnessAsync(Source, trackId, reanalysed);

        // Assert
        Assert.Equal(reanalysed, service.GetLoudness(Source, trackId));
        Assert.Equal(reanalysed, await StoredLoudnessAsync(trackId));
    }

    [Fact]
    public async Task SetLoudnessAsync_publishes_a_change_event()
    {
        // Arrange
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetLoudnessAsync(Source, trackId, Sample);

        // Assert
        var published = Assert.IsType<TrackLoudnessChangedEvent>(Assert.Single(_bus.Published));
        Assert.Equal(Source, published.SourceId);
        Assert.Equal(trackId, published.TrackId);
        Assert.Equal(Sample, published.Loudness);
    }

    [Fact]
    public async Task SetLoudnessAsync_does_not_let_a_tag_read_overwrite_a_deep_analysis()
    {
        // Arrange — a track already carries a deep-analysis measurement.
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetLoudnessAsync(Source, trackId, Sample); // Sample is DeepAnalysis
        _bus.Published.Clear();
        var tagValue = Sample with
        {
            TrackGainDb = 0.0,
            Origin = LoudnessOrigin.ReplayGainTag
        };

        // Act — a later tag scan of the same track tries to write a tag-derived value.
        await service.SetLoudnessAsync(Source, trackId, tagValue);

        // Assert — the deep value stands, and nothing is published (nothing changed).
        Assert.Equal(Sample, service.GetLoudness(Source, trackId));
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task SetLoudnessAsync_lets_a_deep_analysis_overwrite_a_tag_value()
    {
        // Arrange — a track carries only a tag-derived value.
        var service = NewService();
        var trackId = TrackId.Generate();
        var tagValue = Sample with
        {
            TrackGainDb = 0.0,
            Origin = LoudnessOrigin.AppleSoundCheck
        };
        await service.SetLoudnessAsync(Source, trackId, tagValue);

        // Act — a deep sweep measures it properly.
        await service.SetLoudnessAsync(Source, trackId, Sample);

        // Assert — the deep value wins.
        Assert.Equal(Sample, service.GetLoudness(Source, trackId));
    }

    [Fact]
    public async Task Rescan_UpgradesAPreOriginRow_WhenOnlyTheOriginDiffers()
    {
        // Arrange — a migrated row: real values but Origin=None (pre-provenance). This is exactly what a
        // rescanned pre-origin track hits: the tag read reproduces the same numbers with a real origin.
        var service = NewService();
        var trackId = TrackId.Generate();
        var migrated = Sample with
        {
            Origin = LoudnessOrigin.None
        };
        await service.SetLoudnessAsync(Source, trackId, migrated);
        var tagValue = Sample with
        {
            Origin = LoudnessOrigin.AppleSoundCheck
        };

        // Act — replay the scan's dedup + write exactly.
        if (service.GetLoudness(Source, trackId) != tagValue)
        {
            await service.SetLoudnessAsync(Source, trackId, tagValue);
        }

        // Assert — the origin is upgraded from None to the tag source.
        Assert.Equal(LoudnessOrigin.AppleSoundCheck, service.GetLoudness(Source, trackId)!.Origin);
    }

    [Fact]
    public async Task LoadAsync_hydrates_the_cache_from_storage()
    {
        // Arrange
        var trackId = TrackId.Generate();
        await NewService().SetLoudnessAsync(Source, trackId, Sample);
        var fresh = NewService();

        // Act
        await fresh.LoadAsync();

        // Assert
        Assert.Equal(Sample, fresh.GetLoudness(Source, trackId));
    }

    [Fact]
    public async Task GetLoudness_returns_null_for_an_unanalysed_track()
    {
        // Arrange — prime the (empty) cache as LoudnessServiceInitializer would, so the synchronous
        // GetLoudness below takes the lock-free fast path rather than the assert-guarded blocking load.
        // Absence is "unanalysed": null, never a sentinel number (0 dB gain is a valid measured result).
        var service = NewService();
        await service.LoadAsync();

        // Act
        var loudness = service.GetLoudness(Source, TrackId.Generate());

        // Assert
        Assert.Null(loudness);
    }

    [Fact]
    public async Task GetState_is_unanalysed_when_there_is_no_row()
    {
        var service = NewService();
        await service.LoadAsync();

        Assert.Equal(LoudnessState.Unanalysed, service.GetState(Source, TrackId.Generate()));
    }

    [Fact]
    public async Task SetLoudnessAsync_marks_the_track_analysed()
    {
        var service = NewService();
        var trackId = TrackId.Generate();

        await service.SetLoudnessAsync(Source, trackId, Sample);

        Assert.Equal(LoudnessState.Analysed, service.GetState(Source, trackId));
    }

    [Fact]
    public async Task SetFailedAsync_marks_failed_without_a_value()
    {
        var service = NewService();
        var trackId = TrackId.Generate();

        // Act
        await service.SetFailedAsync(Source, trackId);

        // Assert — a resume sees Failed (skip), but there is no measurement to read.
        Assert.Equal(LoudnessState.Failed, service.GetState(Source, trackId));
        Assert.Null(service.GetLoudness(Source, trackId));
        Assert.Equal(LoudnessState.Failed, await StoredStatusAsync(trackId));
    }

    [Fact]
    public async Task SetFailedAsync_does_not_publish_an_event()
    {
        var service = NewService();

        await service.SetFailedAsync(Source, TrackId.Generate());

        // A failure changes nothing on screen (a Failed track reads as unanalysed), so it stays silent.
        Assert.Empty(_bus.Published);
    }

    [Fact]
    public async Task SetLoudnessAsync_after_a_failure_clears_the_failed_state()
    {
        var service = NewService();
        var trackId = TrackId.Generate();
        await service.SetFailedAsync(Source, trackId);

        // Act — a later re-analysis succeeds.
        await service.SetLoudnessAsync(Source, trackId, Sample);

        // Assert
        Assert.Equal(LoudnessState.Analysed, service.GetState(Source, trackId));
        Assert.Equal(Sample, service.GetLoudness(Source, trackId));
    }

    [Fact]
    public async Task LoadAsync_hydrates_the_failed_state_from_storage()
    {
        var trackId = TrackId.Generate();
        await NewService().SetFailedAsync(Source, trackId);
        var fresh = NewService();

        await fresh.LoadAsync();

        Assert.Equal(LoudnessState.Failed, fresh.GetState(Source, trackId));
        Assert.Null(fresh.GetLoudness(Source, trackId));
    }

    private async Task<LoudnessState?> StoredStatusAsync(TrackId trackId)
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var row = await ctx.TrackLoudnesses.AsNoTracking()
            .FirstOrDefaultAsync(r => r.SourceId == Source && r.TrackId == trackId);
        return row?.Status;
    }

    private async Task<Loudness?> StoredLoudnessAsync(TrackId trackId)
    {
        await using var ctx = new AurenaContext(
            new DbContextOptionsBuilder<AurenaContext>().UseSqlite(_connection).Options);
        var row = await ctx.TrackLoudnesses.AsNoTracking()
            .FirstOrDefaultAsync(r => r.SourceId == Source && r.TrackId == trackId);
        return row is null
            ? null
            : new Loudness(
                row.TrackGainDb, row.AlbumGainDb, row.TrackPeak, row.AlbumPeak,
                row.IntegratedLufs, row.ReferenceLufs, row.Origin);
    }
}