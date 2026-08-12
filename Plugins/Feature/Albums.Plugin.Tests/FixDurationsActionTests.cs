// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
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
        var repo = Substitute.For<IAlbumRepository>();
        repo.GetAlbumByIdAsync(Arg.Any<AlbumId>())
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

    private static IServiceScopeFactory ScopeFactoryReturning(IAlbumRepository repo)
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumRepository)).Returns(repo);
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
