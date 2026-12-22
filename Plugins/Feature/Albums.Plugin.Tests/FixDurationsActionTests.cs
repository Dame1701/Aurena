// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.Tools.DurationFix;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;

namespace Albums.Plugin.Tests;

// Execute() launches RunAsync fire-and-forget from a synchronous context-menu invocation, so a fault in it
// (here: the repository lookup throws before any dialog is shown) must be logged rather than vanishing as an
// unobserved-task exception.
public sealed class FixDurationsActionTests
{
    [Fact]
    public async Task Execute_WhenTheWorkFaults_LogsTheFaultInsteadOfSwallowingIt()
    {
        var repo = Substitute.For<IAlbumStoreDouble>();
        repo.GetAlbumByIdReadOnlyAsync(Arg.Any<AlbumId>())
            .Returns(Task.FromException<AlbumEntity?>(new InvalidOperationException("lookup blew up")));
        var logger = new RecordingLogger<FixDurationsAction>();
        var action = new FixDurationsAction(
            Substitute.For<IDurationFixService>(),
            ScopeFactoryReturning(repo),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            logger);

        action.Execute(new AlbumContextInfo(AlbumId.Generate(), "An Album", "An Artist", "path", null));

        // Fire-and-forget: give the wrapped continuation a moment to observe and record the fault.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (logger.Entries.All(e => e.Level != LogLevel.Error) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        var entry = Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    public async Task Execute_WhenTheAlbumsMediaPoolIsGone_WarnsAndDoesNotProbeRelativePaths()
    {
        var repo = Substitute.For<IAlbumStoreDouble>();
        var album = new AlbumEntity("An Album", "An Artist", 2000)
        {
            MediaPoolId = MediaPoolId.Generate()
        };
        album.Tracks.Add(new AlbumTrack("An Artist/An Album/01.flac"));
        repo.GetAlbumByIdReadOnlyAsync(album.Id).Returns(album);
        var fixService = Substitute.For<IDurationFixService>();
        var logger = new RecordingLogger<FixDurationsAction>();
        var action = new FixDurationsAction(
            fixService,
            ScopeFactoryReturning(repo),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IMemoryMessageBus>(),
            logger);

        action.Execute(new AlbumContextInfo(album.Id, "An Album", "An Artist", "path", album.MediaPoolId));

        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (logger.Entries.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        await fixService.DidNotReceiveWithAnyArgs().FixAsync(default!, default!, default);
    }

    private static IServiceScopeFactory ScopeFactoryReturning(IAlbumStoreDouble repo)
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumReader)).Returns(repo);
        provider.GetService(typeof(IAlbumWriter)).Returns(repo);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return factory;
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}