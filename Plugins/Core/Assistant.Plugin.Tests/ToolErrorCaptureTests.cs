// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Assistant.Plugin.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Assistant.Plugin.Tests;

// The diagnostic tap that recovers a tool exception the MCP SDK swallows behind "An error occurred". The SDK
// logs the failure as LogError(exception, "\"{ToolName}\" threw an unhandled exception.", name); these tests
// drive the capturing logger with exactly that shape and assert the real detail reaches the sink, keyed by
// tool and taken once.
public class ToolErrorCaptureTests
{
    [Fact]
    public void Captures_the_exception_detail_keyed_by_tool_name()
    {
        var sink = new ToolInvocationErrorSink();
        var logger = new ToolErrorCapturingLoggerProvider(sink).CreateLogger("McpServer");

        logger.LogError(new InvalidOperationException("provider blew up"),
            "\"{ToolName}\" threw an unhandled exception.", "search_library");

        var detail = sink.TryTake("search_library");
        Assert.NotNull(detail);
        Assert.Contains("InvalidOperationException", detail);
        Assert.Contains("provider blew up", detail);
    }

    [Fact]
    public void Includes_the_inner_cause()
    {
        var sink = new ToolInvocationErrorSink();
        var logger = new ToolErrorCapturingLoggerProvider(sink).CreateLogger("McpServer");
        var exception = new InvalidOperationException("outer", new ArgumentNullException("platform"));

        logger.LogError(exception, "\"{ToolName}\" threw an unhandled exception.", "play");

        var detail = sink.TryTake("play");
        Assert.Contains("outer", detail);
        Assert.Contains("ArgumentNullException", detail);
    }

    [Fact]
    public void Ignores_logs_without_an_exception()
    {
        var sink = new ToolInvocationErrorSink();
        var logger = new ToolErrorCapturingLoggerProvider(sink).CreateLogger("McpServer");

        logger.LogInformation("\"{ToolName}\" completed. IsError = {IsError}.", "play", false);

        Assert.Null(sink.TryTake("play"));
    }

    [Fact]
    public void Ignores_exception_logs_that_name_no_tool()
    {
        var sink = new ToolInvocationErrorSink();
        var logger = new ToolErrorCapturingLoggerProvider(sink).CreateLogger("McpServer");

        // A prompt/resource failure log carries an exception but no ToolName field — not a tool call.
        logger.LogError(new Exception("boom"), "ReadResource \"{ResourceUri}\" threw.", "res://x");

        Assert.Null(sink.TryTake("res://x"));
    }

    [Fact]
    public void Take_is_once_only()
    {
        var sink = new ToolInvocationErrorSink();
        sink.Record("play", "detail");

        Assert.Equal("detail", sink.TryTake("play"));
        Assert.Null(sink.TryTake("play"));
    }
}