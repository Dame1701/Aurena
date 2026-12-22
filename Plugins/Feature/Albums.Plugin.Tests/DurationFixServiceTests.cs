// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Tools.DurationFix;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Albums.Plugin.Tests;

// Cancelling a duration fix is the user stopping early, not a failure: the tracks not yet reached must not
// be counted as failed and the run must end with the counts so far rather than throwing.
public sealed class DurationFixServiceTests
{
    [Fact]
    public async Task FixAsync_WhenCancelledWhileRunning_EndsWithoutThrowingOrCountingFailures()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var service = new DurationFixService(NewScopeFactory(), NullLogger<DurationFixService>.Instance);
        var progress = new CancelOnFirstReport(cts);

        // Act
        var result = await service.FixAsync(TestData.Tracks, progress, cts.Token);

        // Assert
        Assert.Equal(new DurationFixResult(0, 0, 0), result);
    }

    private static IServiceScopeFactory NewScopeFactory()
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(Substitute.For<IAlbumStoreDouble>());
        provider.GetService(typeof(IAlbumWriter)).Returns(Substitute.For<IAlbumStoreDouble>());
        provider.GetService(typeof(IUnitOfWork<AlbumContext>)).Returns(Substitute.For<IUnitOfWork<AlbumContext>>());
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var scopeFactory = Substitute.For<IServiceScopeFactory>();
        scopeFactory.CreateScope().Returns(scope);
        return scopeFactory;
    }

    private sealed class CancelOnFirstReport(CancellationTokenSource cts) : IProgress<DurationFixProgress>
    {
        public void Report(DurationFixProgress value)
        {
            cts.Cancel();
        }
    }

    private static class TestData
    {
        public static readonly IReadOnlyList<(TrackId Id, string AbsolutePath, TimeSpan StoredDuration, string Name)> Tracks =
        [
            (TrackId.Generate(), "/music/one.flac", TimeSpan.FromMinutes(3), "One"),
            (TrackId.Generate(), "/music/two.flac", TimeSpan.FromMinutes(4), "Two")
        ];
    }
}
