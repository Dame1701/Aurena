// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Assistant.Plugin.Agent;

// One tool execution surfaced by the loop so a host can show what actually ran (execution transparency).
// Emitted twice per call: once when the call starts (Result null) and once when it returns (Result set) —
// the mini player shows just the acting step. Formatting is the host's job, which is why the raw pieces
// are carried rather than a preformatted line. Description is the tool's own declared summary (from its
// MCP metadata), so a host can tell the user what the action does.
internal readonly record struct ToolActivity(string Tool, string Arguments, string? Result, string Description);