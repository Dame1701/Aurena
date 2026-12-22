// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;
using Microsoft.Extensions.Logging;

namespace Aurena.Tests.UI;

// FireAndForget.Run guards the deliberate "launch and don't await" sites: a throw from the launched task must
// be logged rather than vanishing as an unobserved-task exception.
public sealed class FireAndForgetTests
{
    [Fact]
    public async Task Run_WhenWorkThrows_LogsTheFaultInsteadOfLettingItVanish()
    {
        var logger = new RecordingLogger();

        FireAndForget.Run(() => Task.FromException(new InvalidOperationException("boom")), logger);

        // Fire-and-forget: give the wrapped continuation a moment to observe and record the fault.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (logger.Entries.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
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