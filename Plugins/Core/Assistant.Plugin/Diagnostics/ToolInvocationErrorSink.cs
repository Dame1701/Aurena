// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;

namespace Assistant.Plugin.Diagnostics;

// Bridges the MCP server's swallowed tool exceptions to the client side of the in-process loop. When a tool
// throws, the SDK logs it and returns an opaque "An error occurred." to the caller; this sink captures the
// real detail (keyed by tool name) from that log so AgentLoop can substitute it into the result the mini
// player shows. Take-once, so a later successful call never re-surfaces a stale error.
//
// A shared singleton because the two ends live either side of the loopback MCP boundary but in one process:
// the server writes to it (via ToolErrorCapturingLoggerProvider), the client reads from it (AgentLoop).
internal sealed class ToolInvocationErrorSink
{
    private readonly ConcurrentDictionary<string, string> _byTool = new(StringComparer.Ordinal);

    // Records the most recent failure detail for a tool, overwriting any earlier un-taken one.
    public void Record(string tool, string detail) => _byTool[tool] = detail;

    // Returns and clears the pending error for a tool, or null if none is waiting.
    public string? TryTake(string tool) => _byTool.TryRemove(tool, out var detail) ? detail : null;
}