// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;

namespace Assistant.Plugin.Diagnostics;

// A minimal logging provider installed on the MCP server (whose own providers are otherwise cleared) purely
// to capture tool-invocation exceptions. The SDK logs each failure with the exception attached and the tool
// name as a structured field ("{ToolName}" threw an unhandled exception.); this records that into the shared
// sink and drops everything else on the floor — it is a diagnostic tap, not a general logging destination.
internal sealed class ToolErrorCapturingLoggerProvider(ToolInvocationErrorSink sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(sink);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(ToolInvocationErrorSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        // Enabled for everything the upstream filter lets through; the real gate (an attached exception plus a
        // ToolName field) is applied in Log, so we don't depend on the SDK's chosen level for tool failures.
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (exception is null || state is not IReadOnlyList<KeyValuePair<string, object?>> fields)
            {
                return;
            }

            // The tool-call failure log names the tool in a "ToolName" field; the prompt/resource failure logs
            // don't, so keying on it also scopes capture to tool calls (the only ones AgentLoop can correlate).
            foreach (var field in fields)
            {
                if (field.Key == "ToolName" && field.Value is { } name)
                {
                    sink.Record(name.ToString()!, Describe(exception));
                    return;
                }
            }
        }

        // The exception chain's messages, innermost cause included — enough to diagnose from the mini player
        // without dragging a full stack trace onto the outcome line.
        private static string Describe(Exception exception)
        {
            var messages = new List<string>();
            for (var current = exception; current is not null; current = current.InnerException)
            {
                messages.Add($"{current.GetType().Name}: {current.Message}");
            }

            return string.Join(" → ", messages);
        }
    }
}