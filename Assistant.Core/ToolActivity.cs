// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Assistant.Core;

// One tool execution surfaced by the loop so a host can show what actually ran (execution transparency).
// Emitted twice per call: once when the call starts (Result null) and once when it returns (Result set) —
// a console prints the call then its output; a UI can show just the acting step. Formatting is the host's
// job, which is why the raw pieces are carried rather than a preformatted line. Description is the tool's
// own declared summary (from its MCP metadata), so a host can tell the user what the action does.
public readonly record struct ToolActivity(string Tool, string Arguments, string? Result, string Description);
